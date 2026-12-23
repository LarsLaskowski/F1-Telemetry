using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.EventArgs;
using F1Server.Core.Interfaces;
using F1Server.Core.Observability;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Data.Events;
using F1Server.Db.Entity;
using F1Server.Service.Cache;
using F1Server.Service.Runtime;
using F1Server.Telemetry;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace F1Server.Service;

/// <summary>
/// Base client to receive packets from F1 20xx game
/// </summary>
public sealed class TelemetryClient : ITelemetryClient, IDisposable
{
    #region Fields

    private readonly IServiceProvider _serviceProvider;

    private readonly bool _useDatabase;
    private readonly int _port = 20777;
    private readonly Channel<ReceivedPacketData> _packetChannel;
    private readonly Channel<(ReceivedPacketData? Packet, SessionChangedEventArgs? FinishedSession)> _logPacketChannel;
    private readonly System.Timers.Timer _timeoutTimer;
    private readonly System.Timers.Timer _statisticsTimer;
    private readonly F1ServerApplicationData _applicationData;
    private readonly PacketProcessor _packetProcessor;
    private readonly IWebHosting? _webHosting;
    private readonly Lock _enqueueLock = new();
    private UdpClient? _udpClient;
    private TcpListener? _tcpServer;
    private IPEndPoint? _ipEndpoint;
    private CancellationTokenSource _cts = new();
    private CancellationTokenSource _ctsLog = new();
    private int _packetWorkerStarted;
    private int _loggingWorkerStarted;
    private bool _statisticsTimerRunning;
    private bool _isDisposed;
    private long _queuedPackets;
    private long _lastPacketReceivedTicks;
    private ulong _lastReceivedSessionId;
    private ushort _lastLoggedGameVersion;
    private ulong _lastLoggedSessionId;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    /// <param name="useDatabase">Database information seems to exists</param>
    /// <param name="useWebHosting">Activating web interface</param>
    /// <param name="port">Optional port, 0 keeps the configured default port</param>
    public TelemetryClient(IServiceProvider serviceProvider, bool useDatabase, bool useWebHosting, int port = 0)
    {
        using var currentActity = AppActivity.SrvSource.StartActivity("TelemetryClient-Create");

        if (port != 0)
        {
            _port = port;
        }

        _serviceProvider = serviceProvider;
        _useDatabase = useDatabase;

        _applicationData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

        _applicationData.TelemetryWriter = new TelemetryWriter(serviceProvider);

        _applicationData.Statistics.SessionChanged += OnStatisticsSessionChanged;

        Logger = _applicationData.Logger;

        _packetProcessor = new PacketProcessor(serviceProvider, useDatabase);

        _packetProcessor.PacketReceived += OnPacketReceived;

        var channelOptions = new UnboundedChannelOptions
                             {
                                 SingleReader = true
                             };

        _packetChannel = Channel.CreateUnbounded<ReceivedPacketData>(channelOptions);
        _logPacketChannel = Channel.CreateUnbounded<(ReceivedPacketData? Packet, SessionChangedEventArgs? FinishedSession)>(channelOptions);

        _timeoutTimer = new System.Timers.Timer(ConstData.TimeoutInMs)
                        {
                            AutoReset = true
                        };

        _timeoutTimer.Elapsed += OnTimerElapsed;

        _statisticsTimer = new System.Timers.Timer(ConstData.StatisticTimeoutInMs)
                           {
                               AutoReset = true
                           };

        _statisticsTimer.Elapsed += OnStatisticTimerElapsed;

        if (useWebHosting)
        {
            // The hosting implementation is registered by the startup project, so the service layer stays independent
            // of the transport layer
            _webHosting = serviceProvider.GetService<IWebHosting>();

            if (_webHosting is null)
            {
                Logger?.WebHostingNotRegistered(nameof(IWebHosting));
            }
        }

        currentActity?.SetStatus(ActivityStatusCode.Ok, "TelemetryClient created");
    }

    #endregion // Constructors

    #region Events

    /// <summary>
    /// Event raised when a received packet indicates a changed game version or a changed session identifier
    /// </summary>
    public event EventHandler<PacketReceivedEventArgs>? PacketReceived;

    /// <summary>
    /// Event, if connection changed
    /// </summary>
    public event EventHandler<bool>? ConnectionStatusChanged;

    /// <summary>
    /// Event, if something went wrong while processing packet
    /// </summary>
    public event EventHandler<string?>? ProcessingError;

    /// <summary>
    /// Event for current statistics
    /// </summary>
    public event EventHandler<TelemetryStatistics>? StatisticsOutput;

    #endregion // Events

    #region Properties

    /// <summary>
    /// Gets the logger instance used for logging messages and events
    /// </summary>
    public ILogger? Logger { get; }

    /// <summary>
    /// Flag activating packet logging
    /// </summary>
    public bool UsePacketLogging { get; set; }

    /// <summary>
    /// Path for packet logging
    /// </summary>
    public string PacketLoggingPath { get; set; } = string.Empty;

    /// <summary>
    /// Protocol file name for packet logging
    /// </summary>
    public string PacketLoggingProtocolName { get; set; } = string.Empty;

    /// <summary>
    /// Is connected?
    /// </summary>
    public bool IsConnected { get; private set; }

    /// <summary>
    /// Last error
    /// </summary>
    public string? LastError { get; private set; }

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Startup method to initialize the client
    /// </summary>
    /// <returns>Whether the start-up succeeded</returns>
    public bool Startup()
    {
        return Startup(InitializeDatabaseSchema);
    }

    /// <summary>
    /// Start receiving packets
    /// </summary>
    /// <returns>Status</returns>
    public bool StartReceiving()
    {
        var retValue = true;

        var currentActivity = AppActivity.SrvSource.StartActivity("StartReceiving");

        try
        {
            _cts = new CancellationTokenSource();
            _ctsLog = new CancellationTokenSource();
            _udpClient = new UdpClient(_port);
            _ipEndpoint = new IPEndPoint(IPAddress.Any, _port);
            _tcpServer = new TcpListener(IPAddress.Any, _port + 1);

            currentActivity?.AddTag("f1.receiving_port", _port);
            currentActivity?.AddTag("f1.tcp_receiving_port", _port + 1);

            _tcpServer.Start();

            StartPacketProcessingWorker();

            if (_webHosting is not null && _webHosting.IsRunning == false)
            {
                _webHosting.StartWebHosting(_serviceProvider);
            }

            Volatile.Write(ref _lastPacketReceivedTicks, DateTime.UtcNow.Ticks);

            // Runs permanently while receiving; the elapsed handler checks the last packet timestamp
            _timeoutTimer.Start();

            // Start receiving first data
            _udpClient.BeginReceive(new AsyncCallback(ReceiveCallback), null);

            using (ExecutionContext.SuppressFlow())
            {
                Task.Run(() => ReceiveReplayPackets(_cts.Token), _cts.Token);
            }

            _applicationData.IsReceiving = true;

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
        catch (Exception ex)
        {
            LastError = ex.ToString();

            currentActivity?.SetStatus(ActivityStatusCode.Error, ex.ToString());

            Logger?.ErrorStartingReceiving(ex);

            retValue = false;
        }

        currentActivity?.Stop();
        currentActivity?.Dispose();

        return retValue;
    }

    /// <summary>
    /// Receive data from a file
    /// </summary>
    /// <param name="recvData">File content</param>
    /// <returns>Result</returns>
    public bool ReceiveDataFromFile(byte[] recvData)
    {
        var retValue = false;

        // Nothing else may be running
        if (IsConnected == false
            && UsePacketLogging == false
            && recvData?.Length > 0
            && _udpClient == null)
        {
            var packetData = new ReceivedPacketData();

            packetData.SetRawData(recvData);

            bool hasNoSessionId;

            lock (_enqueueLock)
            {
                hasNoSessionId = ResolveSessionId(packetData);
            }

            if (hasNoSessionId)
            {
                Logger?.PacketWithoutSessionId(packetData.PacketHeader?.PacketType, packetData.PacketHeader?.UniqueSessionId ?? 0);
            }

            retValue = _packetProcessor.ProcessPacket(packetData);

            if (retValue == false)
            {
                ProcessingError?.Invoke(this, _packetProcessor.LastError);
            }
        }

        return retValue;
    }

    /// <summary>
    /// Enqueues one received replay packet for processing and updates statistics and metrics
    /// </summary>
    /// <param name="recvBuf">Buffer containing the packet payload</param>
    /// <param name="packetLength">Length of the packet payload in bytes</param>
    internal void EnqueueReplayPacket(byte[] recvBuf, int packetLength)
    {
        _applicationData.Statistics.IncrementPacketsReceived();

        Volatile.Write(ref _lastPacketReceivedTicks, DateTime.UtcNow.Ticks);

        var packetData = new ReceivedPacketData();

        packetData.SetRawData(recvBuf.AsSpan(0, packetLength).ToArray());

        if (Logger?.IsEnabled(LogLevel.Trace) == true)
        {
            Logger.ReceivedTcpPacket(packetLength);
        }

        Interlocked.Increment(ref _queuedPackets);

        _applicationData.Statistics.PacketsInQueue = _queuedPackets;

        EnqueueReceivedPacket(packetData);

        _applicationData.AppMetrics?.PacketsReceived.Add(1);
        _applicationData.AppMetrics?.PacketsInQueue.Record(Interlocked.Read(ref _queuedPackets));
    }

    /// <summary>
    /// Startup method to initialize the client with the given database initialization
    /// </summary>
    /// <param name="initializeDatabase">Action that initializes the database</param>
    /// <returns>Whether the start-up succeeded</returns>
    internal bool Startup(Action initializeDatabase)
    {
        using var currentActity = AppActivity.SrvSource.StartActivity("TelemetryClient-Startup");

        if (_useDatabase)
        {
            try
            {
                initializeDatabase();
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();

                currentActity?.AddException(ex);

                Logger?.ErrorInitializingDatabase(ex);
            }

            if (string.IsNullOrEmpty(LastError))
            {
                try
                {
                    DriverRepositoryCache.LoadDrivers();
                    TeamRepositoryCache.LoadTeams();
                    TrackRepositoryCache.LoadTracks();
                    NationalityRepositoryCache.LoadNationalities();
                }
                catch (Exception ex)
                {
                    LastError = ex.ToString();

                    currentActity?.AddException(ex);

                    Logger?.ErrorLoadingCacheData(ex);
                }
            }
        }

        currentActity?.SetStatus(string.IsNullOrEmpty(LastError) ? ActivityStatusCode.Ok : ActivityStatusCode.Error, "TelemetryClient started");

        return string.IsNullOrEmpty(LastError);
    }

    /// <summary>
    /// Resolves the session id of a received packet and enqueues it for logging and processing
    /// </summary>
    /// <param name="packetData">Received packet</param>
    internal void EnqueueReceivedPacket(ReceivedPacketData packetData)
    {
        bool hasNoSessionId;

        lock (_enqueueLock)
        {
            hasNoSessionId = ResolveSessionId(packetData);

            // The logging queue must be written before the packet queue: the session summary is queued for logging when the
            // processing worker detects the change, and has to follow every packet received before
            EnqueueLoggingPacket(packetData);

            _packetChannel.Writer.TryWrite(packetData);
        }

        if (hasNoSessionId)
        {
            Logger?.PacketWithoutSessionId(packetData.PacketHeader?.PacketType, packetData.PacketHeader?.UniqueSessionId ?? 0);
        }
    }

    /// <summary>
    /// Creates the database and applies the migrations
    /// </summary>
    private void InitializeDatabaseSchema()
    {
        using (var dbFactory = RepositoryFactory.InitDatabase(_serviceProvider))
        {
            dbFactory.InitDatabase();
        }
    }

    #endregion // Methods

    #region Static methods

    /// <summary>
    /// Checks whether the receive timeout window has elapsed since the last received packet
    /// </summary>
    /// <param name="lastPacketReceivedTicks">Timestamp in UTC ticks of the last received packet</param>
    /// <param name="currentTicks">Current timestamp in UTC ticks</param>
    /// <returns>True if the elapsed time exceeds <see cref="ConstData.TimeoutInMs"/>, otherwise false</returns>
    internal static bool IsReceiveTimeoutElapsed(long lastPacketReceivedTicks, long currentTicks)
    {
        return currentTicks - lastPacketReceivedTicks > ConstData.TimeoutInMs * TimeSpan.TicksPerMillisecond;
    }

    /// <summary>
    /// Reads the four byte little endian length prefix that precedes every replay packet on the shared connection
    /// </summary>
    /// <param name="stream">Stream to read the length prefix from</param>
    /// <param name="lengthPrefix">Reusable buffer that receives the length prefix bytes</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>The length of the following packet, or zero when the connection was closed by the client</returns>
    internal static async Task<int> ReadReplayPacketLengthAsync(Stream stream, byte[] lengthPrefix, CancellationToken cancellationToken)
    {
        var totalRead = 0;

        while (totalRead < lengthPrefix.Length)
        {
            var read = await stream.ReadAsync(lengthPrefix.AsMemory(totalRead, lengthPrefix.Length - totalRead), cancellationToken).ConfigureAwait(false);

            if (read == 0)
            {
                // The client closed the connection cleanly
                return 0;
            }

            totalRead += read;
        }

        return BinaryPrimitives.ReadInt32LittleEndian(lengthPrefix);
    }

    /// <summary>
    /// Reads one length-prefixed replay packet from the shared connection into the receive buffer
    /// </summary>
    /// <param name="stream">Stream to read the packet from</param>
    /// <param name="lengthPrefix">Reusable buffer that receives the length prefix bytes</param>
    /// <param name="recvBuf">Buffer that receives the packet payload</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>The length of the received packet, or zero when the connection was closed or the announced length is outside the valid range</returns>
    internal static async Task<int> ReadReplayPacketAsync(Stream stream, byte[] lengthPrefix, byte[] recvBuf, CancellationToken cancellationToken)
    {
        var packetLength = await ReadReplayPacketLengthAsync(stream, lengthPrefix, cancellationToken).ConfigureAwait(false);

        // Zero signals a client-closed connection, an out-of-range length signals a framing error
        if (packetLength <= 0 || packetLength > recvBuf.Length)
        {
            return 0;
        }

        await stream.ReadExactlyAsync(recvBuf.AsMemory(0, packetLength), cancellationToken).ConfigureAwait(false);

        return packetLength;
    }

    /// <summary>
    /// Records a best-effort <c>ProcessCurrentPacket</c> span for a high-frequency packet, backdating the span to
    /// when processing started, but only when it failed or exceeded <see cref="ConstData.SlowPacketProcessingThresholdMs"/> -
    /// this keeps span volume down for the common case while preserving visibility into slow or failed outliers
    /// </summary>
    /// <param name="packetData">Received packet data</param>
    /// <param name="elapsed">Elapsed processing time</param>
    /// <param name="isProcessed">Whether the packet was processed successfully</param>
    /// <param name="lastError">Error message reported by the packet processor, if processing failed</param>
    internal static void RecordSlowPacketActivity(ReceivedPacketData packetData, TimeSpan elapsed, bool isProcessed, string? lastError)
    {
        if (isProcessed && elapsed.TotalMilliseconds <= ConstData.SlowPacketProcessingThresholdMs)
        {
            return;
        }

        using var currentActivity = AppActivity.SrvSource.StartActivity("ProcessCurrentPacket", ActivityKind.Internal, null, startTime: DateTime.UtcNow - elapsed);

        currentActivity?.AddTag("f1.packet_id", packetData.PacketNumber);
        currentActivity?.AddTag("f1.session_id", packetData.PacketHeader?.UniqueSessionId);
        currentActivity?.AddTag("f1.packet_type", packetData.PacketHeader?.PacketType);
        currentActivity?.AddTag("f1.process_time_ms", elapsed.TotalMilliseconds);

        if (isProcessed)
        {
            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
        else
        {
            currentActivity?.AddTag("f1.packet_process_error", lastError);
            currentActivity?.SetStatus(ActivityStatusCode.Error, "Packet processed with error");
        }
    }

    /// <summary>
    /// Check logging directory and create it if neccessary
    /// </summary>
    /// <param name="pathToLog">Logging path</param>
    private static void CheckAndCreateLoggingPath(string pathToLog)
    {
        if (Directory.Exists(pathToLog) == false)
        {
            Directory.CreateDirectory(pathToLog);
        }
    }

    /// <summary>
    /// Opens the protocol file for appending and creates its directory when it is missing
    /// </summary>
    /// <param name="protocolFile">Path of the protocol file</param>
    /// <returns>Writer of the protocol file</returns>
    private static StreamWriter OpenProtocolWriter(string protocolFile)
    {
        var directory = Path.GetDirectoryName(protocolFile);

        if (string.IsNullOrEmpty(directory) == false)
        {
            Directory.CreateDirectory(directory);
        }

        return new StreamWriter(new FileStream(protocolFile, FileMode.Append, FileAccess.Write, FileShare.Read));
    }

    /// <summary>
    /// Replace file path tokens
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="sessionId">Session id</param>
    /// <param name="pathToLog">Logging path</param>
    /// <returns>Replaced path</returns>
    private static string ReplaceFilePathTokens(ushort gameVersion, ulong sessionId, string pathToLog)
    {
        if (string.IsNullOrEmpty(pathToLog) == false)
        {
            // #version is replaced with game version (2020, 2021, ...)
            pathToLog = pathToLog.Replace("#version", $"{gameVersion}", StringComparison.OrdinalIgnoreCase);

            // #session is replaced with current session id
            pathToLog = pathToLog.Replace("#session", $"{sessionId}", StringComparison.OrdinalIgnoreCase);
        }

        return pathToLog;
    }

    /// <summary>
    /// Replace token in file path
    /// </summary>
    /// <param name="packetHeader">Packet header</param>
    /// <param name="pathToLog">Logging path</param>
    /// <returns>Replaced logging path</returns>
    private static string ReplaceFilePathTokens(PacketHeader? packetHeader, string pathToLog)
    {
        if (packetHeader != null && string.IsNullOrEmpty(pathToLog) == false)
        {
            pathToLog = ReplaceFilePathTokens(packetHeader.GameVersion, packetHeader.UniqueSessionId, pathToLog);

            if (pathToLog.Contains("#packettype", StringComparison.OrdinalIgnoreCase))
            {
                var packetSubDir = packetHeader.PacketType switch
                                   {
                                       PacketTypes.LapData => "lapdata",
                                       PacketTypes.Motion => "motion",
                                       PacketTypes.Session => "session",
                                       PacketTypes.CarSetups => "car-setups",
                                       PacketTypes.CarDamage => "car-damage",
                                       PacketTypes.CarStatus => "car-status",
                                       PacketTypes.CarTelemetry => "car-telemetry",
                                       PacketTypes.CarTelemetry2 => "car-telemetry-2",
                                       PacketTypes.Event => "event",
                                       PacketTypes.FinalClassification => "finalclassification",
                                       PacketTypes.LobbyInfo => "lobby",
                                       PacketTypes.Participants => "participants",
                                       PacketTypes.SessionHistory => "session-history",
                                       PacketTypes.TyreSets => "tyresets",
                                       PacketTypes.MotionEx => "motionex",
                                       PacketTypes.TimeTrial => "timetrial",
                                       PacketTypes.LapPositions => "lappositions",
                                       _ => "not-specified"
                                   };

                pathToLog = pathToLog.Replace("#packettype", packetSubDir, StringComparison.OrdinalIgnoreCase);
            }
        }

        return pathToLog;
    }

    #endregion // Static methods

    #region Private methods

    /// <summary>
    /// Callback method for every single packet
    /// </summary>
    /// <param name="result">Async result</param>
    private void ReceiveCallback(IAsyncResult result)
    {
        // Closing the UDP client during disposal completes the pending receive, so this callback runs one last time
        if (Volatile.Read(ref _isDisposed))
        {
            return;
        }

        var udpClient = _udpClient;

        if (udpClient == null || _ipEndpoint == null)
        {
            Logger?.UdpClientNotInitialized();

            return;
        }

        if (IsConnected == false)
        {
            IsConnected = true;

            ConnectionStatusChanged?.Invoke(this, true);
        }

        _applicationData.Statistics.IncrementPacketsReceived();

        _applicationData.AppMetrics?.PacketsReceived.Add(1);

        Volatile.Write(ref _lastPacketReceivedTicks, DateTime.UtcNow.Ticks);

        try
        {
            StartStatisticsTimer();

            var recvData = udpClient.EndReceive(result, ref _ipEndpoint);

            Interlocked.Increment(ref _queuedPackets);

            var packetData = new ReceivedPacketData();

            packetData.SetRawData(recvData);

            if (Logger?.IsEnabled(LogLevel.Trace) == true)
            {
                Logger.ReceivedUdpPacket(recvData.Length);
            }

            _applicationData.Statistics.PacketsInQueue = _queuedPackets;

            // Enqueue the received data for logging and processing
            EnqueueReceivedPacket(packetData);

            _applicationData.AppMetrics?.PacketsInQueue.Record(Interlocked.Read(ref _queuedPackets));
        }
        catch (ObjectDisposedException)
        {
            // The client is being disposed concurrently, so there is nothing left to receive
            return;
        }
        catch (Exception ex)
        {
            Logger?.ErrorReceivingUdpPacket(ex);
        }

        ContinueReceiving(udpClient);
    }

    /// <summary>
    /// Starts the statistics timer with the first received packet
    /// </summary>
    private void StartStatisticsTimer()
    {
        if (_statisticsTimerRunning == false
            && _statisticsTimer != null)
        {
            _statisticsTimerRunning = true;

            _statisticsTimer.Start();
        }
    }

    /// <summary>
    /// Starts receiving the next UDP packet unless the client is being disposed
    /// </summary>
    /// <param name="udpClient">UDP client to receive the next packet with</param>
    private void ContinueReceiving(UdpClient udpClient)
    {
        if (Volatile.Read(ref _isDisposed))
        {
            return;
        }

        try
        {
            udpClient.BeginReceive(new AsyncCallback(ReceiveCallback), null);
        }
        catch (ObjectDisposedException ex)
        {
            Logger?.UdpClientDisposed(ex);
        }
    }

    /// <summary>
    /// Timeout timer elapsed
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="elapsedEventArgs">Event argument</param>
    private void OnTimerElapsed(object? sender, System.Timers.ElapsedEventArgs elapsedEventArgs)
    {
        if (IsReceiveTimeoutElapsed(Volatile.Read(ref _lastPacketReceivedTicks), DateTime.UtcNow.Ticks) == false)
        {
            return;
        }

        // Report the lost connection only on the state transition
        if (IsConnected)
        {
            IsConnected = false;

            ConnectionStatusChanged?.Invoke(this, false);
        }
    }

    /// <summary>
    /// Timeout statistic timer elapsed
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="elapsedEventArgs">Event argument</param>
    private void OnStatisticTimerElapsed(object? sender, System.Timers.ElapsedEventArgs elapsedEventArgs)
    {
        StatisticsOutput?.Invoke(this, _applicationData.Statistics);

        // No connection and no packets? Stop the timer
        if (IsConnected == false && _applicationData.Statistics.PacketsInQueue == 0)
        {
            _statisticsTimer.Stop();

            _statisticsTimerRunning = false;
        }
    }

    /// <summary>
    /// Packet received event method
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="packetReceivedEventArgs">Event argument</param>
    private void OnPacketReceived(object? sender, PacketReceivedEventArgs packetReceivedEventArgs)
    {
        PacketReceived?.Invoke(this, packetReceivedEventArgs);
    }

    /// <summary>
    /// Event, if a session changed
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="sessionChangedEventArgs">Eventdata</param>
    private void OnStatisticsSessionChanged(object sender, SessionChangedEventArgs sessionChangedEventArgs)
    {
        if (sessionChangedEventArgs.LastSessionId > 0 && string.IsNullOrEmpty(PacketLoggingProtocolName) == false)
        {
            // The statistics reuse their metrics object, so the next session change would overwrite the numbers
            var lastSessionMetrics = new PacketsPerSessionMetrics();

            lastSessionMetrics.CopyFrom(sessionChangedEventArgs.LastSessionMetrics);

            var finishedSession = new SessionChangedEventArgs(sessionChangedEventArgs.CurrentSessionGameVersion,
                                                              sessionChangedEventArgs.LastSessionGameVersion,
                                                              sessionChangedEventArgs.CurrentSessionId,
                                                              sessionChangedEventArgs.LastSessionId,
                                                              lastSessionMetrics);

            EnqueueLoggingEntry((null, finishedSession));
        }
    }

    /// <summary>
    /// Process all packets from queue
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    private void ProcessCurrentPackets(CancellationToken cancellationToken)
    {
        var runWatch = new Stopwatch();

        while (_packetChannel.Reader.TryRead(out var packetData))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            Interlocked.Decrement(ref _queuedPackets);

            _applicationData.AppMetrics?.PacketsInQueue.Record(Interlocked.Read(ref _queuedPackets));

            if (Logger?.IsEnabled(LogLevel.Trace) == true)
            {
                Logger.ProcessingPacket(packetData.PacketNumber, packetData.PacketHeader?.PacketType, packetData.PacketHeader?.UniqueSessionId);
            }

            ProcessSinglePacket(packetData, runWatch);
        }
    }

    /// <summary>
    /// Processes one dequeued packet: dispatches it to the packet processor,
    /// records the (possibly gated) tracing span and updates processing statistics
    /// </summary>
    /// <param name="packetData">Received packet data</param>
    /// <param name="runWatch">Reusable stopwatch used to measure the processing time</param>
    private void ProcessSinglePacket(ReceivedPacketData packetData, Stopwatch runWatch)
    {
        var isHighFrequencyPacket = AppActivity.IsHighFrequencyPacketType(packetData.PacketHeader?.PacketType);

        var currentActivity = isHighFrequencyPacket
                                  ? null
                                  : AppActivity.SrvSource.StartActivity("ProcessCurrentPacket", ActivityKind.Internal, null);

        currentActivity?.AddTag("f1.packet_id", packetData.PacketNumber);
        currentActivity?.AddTag("f1.session_id", packetData.PacketHeader?.UniqueSessionId);
        currentActivity?.AddTag("f1.packet_type", packetData.PacketHeader?.PacketType);

        currentActivity?.SetStatus(ActivityStatusCode.Ok);

        // A packet without its own session id is marked, whether it inherited the id or not
        if (packetData.PacketHeader?.UniqueSessionId == 0 || packetData.IsSessionIdInherited)
        {
            currentActivity?.SetStatus(ActivityStatusCode.Error, "Packet without session id");
        }

        if (packetData.PacketHeader is { IsSupportedGameVersion: true })
        {
            _applicationData.Statistics.CheckChangeSession(packetData.PacketHeader.UniqueSessionId, packetData.PacketHeader.GameVersion);
        }

        _applicationData.Statistics.PacketsInQueue = _queuedPackets;

        runWatch.Restart();

        var isProcessed = _packetProcessor.ProcessPacket(packetData);

        runWatch.Stop();

        if (isProcessed == false)
        {
            RecordPacketProcessingError(currentActivity);
        }

        if (isHighFrequencyPacket)
        {
            RecordSlowPacketActivity(packetData, runWatch.Elapsed, isProcessed, _packetProcessor.LastError);
        }

        _applicationData.Statistics.PacketsInProcessorQueue = _packetProcessor.QueuedPackets;

        _applicationData.Statistics.TotalPacketsProcessed++;
        _applicationData.Statistics.TotalPacketProcessingTime += runWatch.Elapsed.TotalMilliseconds;

        _applicationData.AppMetrics?.RecordProcessedPacket(packetData.PacketHeader?.PacketType, runWatch.Elapsed.TotalMilliseconds);

        _applicationData.Statistics.CurrentSessionMetrics.UpdatePacketStatistics(packetData.PacketHeader?.PacketType, runWatch.Elapsed.TotalMilliseconds);

        currentActivity?.Stop();
        currentActivity?.Dispose();
    }

    /// <summary>
    /// Updates the error statistics, raises <see cref="ProcessingError"/> and marks the current tracing span as failed
    /// </summary>
    /// <param name="currentActivity">Tracing span for the current packet, if any</param>
    private void RecordPacketProcessingError(Activity? currentActivity)
    {
        _applicationData.Statistics.CurrentSessionMetrics.UnsuccessfullyProcessed++;

        if (string.IsNullOrWhiteSpace(_packetProcessor.LastError) == false)
        {
            ProcessingError?.Invoke(this, _packetProcessor.LastError);

            _applicationData.Statistics.CurrentSessionMetrics.Errors++;

            currentActivity?.SetStatus(ActivityStatusCode.Error, "Packet processed with error");
            currentActivity?.AddTag("f1.packet_process_error", _packetProcessor.LastError);

            Logger?.PacketProcessingFailed(_packetProcessor.LastError);
        }
    }

    /// <summary>
    /// Process current log entries in the order they were queued
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    private void ProcessCurrentLoggingPackets(CancellationToken cancellationToken)
    {
        var runWatch = new Stopwatch();

        while (_logPacketChannel.Reader.TryRead(out var entry))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (entry.Packet is not null)
            {
                LogPacket(entry.Packet, runWatch);
            }
            else if (entry.FinishedSession is not null)
            {
                WriteLastSessionStatistics(entry.FinishedSession.LastSessionId, entry.FinishedSession.LastSessionGameVersion, entry.FinishedSession.LastSessionMetrics);
            }
        }
    }

    /// <summary>
    /// Writes the file and the protocol line of one dequeued packet and updates the logging statistics
    /// </summary>
    /// <param name="packetData">Received packet data</param>
    /// <param name="runWatch">Reusable stopwatch used to measure the logging time</param>
    private void LogPacket(ReceivedPacketData packetData, Stopwatch runWatch)
    {
        _applicationData.Statistics.TotalPacketsLogged++;

        runWatch.Restart();

        if (packetData.PacketHeader?.UniqueSessionId > 0)
        {
            var pathToLog = PacketLoggingPath;

            pathToLog = ReplaceFilePathTokens(packetData.PacketHeader, pathToLog);

            if (string.IsNullOrWhiteSpace(pathToLog) == false)
            {
                using (var writeActivity = AppActivity.SrvSource.StartActivity("WriteToFile", ActivityKind.Internal, null))
                {
                    writeActivity?.AddTag("f1.packet_id", packetData.PacketNumber);
                    writeActivity?.AddTag("f1.session_id", packetData.PacketHeader.UniqueSessionId);
                    writeActivity?.AddTag("f1.packet_type", packetData.PacketHeader.PacketType);

                    try
                    {
                        CheckAndCreateLoggingPath(pathToLog);

                        File.WriteAllBytes($"{pathToLog}/packet-{packetData.PacketHeader.UniqueSessionId}-{packetData.PacketNumber:D8}", packetData.PacketRawData[..packetData.PacketLength].ToArray());

                        WriteSessionStartIfChanged(packetData.PacketHeader);

                        WriteLogProtocol(packetData);

                        writeActivity?.SetStatus(ActivityStatusCode.Ok);
                    }
                    catch (Exception ex)
                    {
                        LastError = ex.ToString();

                        writeActivity?.SetStatus(ActivityStatusCode.Error, ex.ToString());
                        writeActivity?.AddException(ex);

                        Logger?.ErrorWritingPacketToFile(ex);
                    }
                }
            }
        }

        runWatch.Stop();

        _applicationData.AppMetrics?.PacketLoggingTime.Record(runWatch.Elapsed.TotalMilliseconds);

        _applicationData.Statistics.TotalPacketLogTime += runWatch.Elapsed.TotalMilliseconds;
    }

    /// <summary>
    /// Writes a session start line into the protocol when the game version or the session id differs from the
    /// previously logged packet of a supported game version
    /// </summary>
    /// <param name="packetHeader">Header of the logged packet</param>
    private void WriteSessionStartIfChanged(PacketHeader packetHeader)
    {
        if (packetHeader.IsSupportedGameVersion == false
            || (packetHeader.GameVersion == _lastLoggedGameVersion && packetHeader.UniqueSessionId == _lastLoggedSessionId))
        {
            return;
        }

        WriteNewSessionStarts(packetHeader.UniqueSessionId, packetHeader.GameVersion);

        _lastLoggedGameVersion = packetHeader.GameVersion;
        _lastLoggedSessionId = packetHeader.UniqueSessionId;
    }

    /// <summary>
    /// Write protocol for logging
    /// </summary>
    /// <param name="packetData">Received packet data</param>
    private void WriteLogProtocol(ReceivedPacketData packetData)
    {
        var protocolFile = ReplaceFilePathTokens(packetData.PacketHeader, PacketLoggingProtocolName);

        if (string.IsNullOrEmpty(protocolFile) == false)
        {
            using (var writer = OpenProtocolWriter(protocolFile))
            {
                writer.WriteLine($"Timestamp: {packetData.Timestamp:yyyy-MM-dd HH:mm:ss.fff} UTC # Number: {packetData.PacketNumber:D10} | Type: {packetData.PacketHeader?.PacketType,-20}| Length: {packetData.PacketLength}");
            }
        }
    }

    /// <summary>
    /// Gives a packet without a session id the id of the previous supported packet that had one, and remembers the id of a
    /// supported packet that has one. The caller holds <see cref="_enqueueLock"/>
    /// </summary>
    /// <param name="packetData">Received packet</param>
    /// <returns>Whether the packet came without a session id</returns>
    private bool ResolveSessionId(ReceivedPacketData packetData)
    {
        var hasNoSessionId = packetData.PacketHeader is { UniqueSessionId: 0 };
        var packetHeader = packetData.PacketHeader;

        if (packetHeader is { IsSupportedGameVersion: true })
        {
            if (packetHeader.UniqueSessionId == 0)
            {
                if (_lastReceivedSessionId != 0)
                {
                    packetData.InheritSessionId(_lastReceivedSessionId);
                }
            }
            else
            {
                _lastReceivedSessionId = packetHeader.UniqueSessionId;
            }
        }

        return hasNoSessionId;
    }

    /// <summary>
    /// Starts the single long-lived task processing all incoming packets if it was not started yet
    /// </summary>
    private void StartPacketProcessingWorker()
    {
        if (Interlocked.CompareExchange(ref _packetWorkerStarted, 1, 0) == 0)
        {
            _applicationData.Statistics.PacketsInQueue = _queuedPackets;

            using (ExecutionContext.SuppressFlow())
            {
                Task.Run(() => ProcessPacketQueue(_cts.Token), _cts.Token);
            }
        }
    }

    /// <summary>
    /// Enqueues a packet for logging and lazily starts the single long-lived logging task
    /// </summary>
    /// <param name="packetData">Packet data</param>
    private void EnqueueLoggingPacket(ReceivedPacketData packetData)
    {
        // Is logging active?
        if (UsePacketLogging && string.IsNullOrWhiteSpace(PacketLoggingPath) == false)
        {
            EnqueueLoggingEntry((packetData, null));

            _applicationData.AppMetrics?.PacketsLogged.Add(1);
        }
    }

    /// <summary>
    /// Writes an entry into the logging queue and lazily starts the single long-lived logging task
    /// </summary>
    /// <param name="entry">Either a packet to log or a finished session whose summary is due</param>
    private void EnqueueLoggingEntry((ReceivedPacketData? Packet, SessionChangedEventArgs? FinishedSession) entry)
    {
        _logPacketChannel.Writer.TryWrite(entry);

        // Start the task processing all incoming logging entries with the first one
        if (Interlocked.CompareExchange(ref _loggingWorkerStarted, 1, 0) == 0)
        {
            using (ExecutionContext.SuppressFlow())
            {
                Task.Run(() => ProcessPacketLoggingQueue(_ctsLog.Token), _ctsLog.Token);
            }
        }
    }

    #endregion // Private methods

    #region Task methods

    /// <summary>
    /// Task working on the packet channel until the channel is completed or the token is cancelled
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private async Task ProcessPacketQueue(CancellationToken cancellationToken)
    {
        try
        {
            while (await _packetChannel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    ProcessCurrentPackets(cancellationToken);

                    if (Interlocked.Read(ref _queuedPackets) == 0)
                    {
                        _applicationData.Statistics.PacketsInQueue = 0;
                    }
                }
                catch (Exception ex)
                {
                    using var currentActivity = AppActivity.SrvSource.StartActivity("ProcessPacketQueueError", ActivityKind.Internal, null);

                    currentActivity?.SetStatus(ActivityStatusCode.Error, ex.ToString());
                    currentActivity?.AddException(ex);

                    Logger?.ErrorProcessingPacketQueue(ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown was requested, remaining packets are dropped intentionally
        }
    }

    /// <summary>
    /// Receives packets from ReplayClient
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private async Task ReceiveReplayPackets(CancellationToken cancellationToken)
    {
        var recvBuf = new byte[ConstData.MaxReplayPacketLength];
        var lengthPrefix = new byte[sizeof(int)];

        while (cancellationToken.IsCancellationRequested == false && _tcpServer != null)
        {
            var tcpClient = await _tcpServer.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);

            if (tcpClient != null)
            {
                try
                {
                    using (var stream = tcpClient.GetStream())
                    {
                        // A single connection carries many length-prefixed packets until the client closes it
                        while (cancellationToken.IsCancellationRequested == false)
                        {
                            var packetLength = await ReadReplayPacketAsync(stream, lengthPrefix, recvBuf, cancellationToken).ConfigureAwait(false);

                            if (packetLength <= 0)
                            {
                                break;
                            }

                            EnqueueReplayPacket(recvBuf, packetLength);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is SocketException)
                {
                    // An unclean client disconnect (including EndOfStreamException) must not stop the accept loop
                    Logger?.ReplayConnectionClosed(ex);
                }
                finally
                {
                    tcpClient.Close();
                    tcpClient.Dispose();
                }
            }
        }

        _tcpServer?.Stop();

        _tcpServer?.Dispose();

        _tcpServer = null;
    }

    /// <summary>
    /// Task working on the logging packet channel until the channel is completed or the token is cancelled
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>A task representing the asynchronous operation</returns>
    private async Task ProcessPacketLoggingQueue(CancellationToken cancellationToken)
    {
        try
        {
            while (await _logPacketChannel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    ProcessCurrentLoggingPackets(cancellationToken);
                }
                catch (Exception ex)
                {
                    Logger?.ErrorProcessingLoggingQueue(ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutdown was requested, remaining logging packets are dropped intentionally
        }
    }

    /// <summary>
    /// Write new session starts to protocol
    /// </summary>
    /// <param name="newSessionId">New session id</param>
    /// <param name="newGameVersion">New game version</param>
    private void WriteNewSessionStarts(ulong newSessionId, ushort newGameVersion)
    {
        var protocolFile = ReplaceFilePathTokens(newGameVersion, newSessionId, PacketLoggingProtocolName);

        if (string.IsNullOrEmpty(protocolFile) == false)
        {
            using (var writer = OpenProtocolWriter(protocolFile))
            {
                writer.WriteLine($"Timestamp: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} UTC # Session starts   ================================================================================");
            }
        }
    }

    /// <summary>
    /// Write last session statistics to protocol
    /// </summary>
    /// <param name="lastSessionId">Last session id</param>
    /// <param name="lastGameVersion">Last game version</param>
    /// <param name="lastSessionMetrics">Last session metrics</param>
    private void WriteLastSessionStatistics(ulong lastSessionId, ushort lastGameVersion, PacketsPerSessionMetrics lastSessionMetrics)
    {
        try
        {
            WriteSessionSummary(lastSessionId, lastGameVersion, lastSessionMetrics);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger?.ErrorWritingPacketToFile(ex);
        }
    }

    /// <summary>
    /// Writes the summary of the last session into the protocol
    /// </summary>
    /// <param name="lastSessionId">Last session id</param>
    /// <param name="lastGameVersion">Last game version</param>
    /// <param name="lastSessionMetrics">Last session metrics</param>
    private void WriteSessionSummary(ulong lastSessionId, ushort lastGameVersion, PacketsPerSessionMetrics lastSessionMetrics)
    {
        var protocolFile = ReplaceFilePathTokens(lastGameVersion, lastSessionId, PacketLoggingProtocolName);

        if (string.IsNullOrEmpty(protocolFile) == false)
        {
            using (var writer = OpenProtocolWriter(protocolFile))
            {
                if (lastSessionMetrics != null)
                {
                    writer.WriteLine("------------------------------------------------------------------------------------------------------");

                    writer.WriteLine($"Total packets received               : {lastSessionMetrics.TotalPacketsReceived,-6}");
                    writer.WriteLine($"Errors occurred                      : {lastSessionMetrics.Errors,-6}");
                    writer.WriteLine($"Session packets received             : {lastSessionMetrics.Session.Received,-6} (avg: {lastSessionMetrics.Session.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Lap packets received                 : {lastSessionMetrics.LapData.Received,-6} (avg: {lastSessionMetrics.LapData.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Event packets received               : {lastSessionMetrics.Event.Received,-6} (avg: {lastSessionMetrics.Event.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Participants packets received        : {lastSessionMetrics.Participants.Received,-6} (avg: {lastSessionMetrics.Participants.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Car telemetry packets received       : {lastSessionMetrics.CarTelemetry.Received,-6} (avg: {lastSessionMetrics.CarTelemetry.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Car status packets received          : {lastSessionMetrics.CarStatus.Received,-6} (avg: {lastSessionMetrics.CarStatus.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Car setup packets received           : {lastSessionMetrics.CarSetups.Received,-6} (avg: {lastSessionMetrics.CarSetups.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Car damage packets received          : {lastSessionMetrics.CarDamage.Received,-6} (avg: {lastSessionMetrics.CarDamage.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Motion packets received              : {lastSessionMetrics.Motion.Received,-6} (avg: {lastSessionMetrics.Motion.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"MotionEx packets received            : {lastSessionMetrics.MotionEx.Received,-6} (avg: {lastSessionMetrics.MotionEx.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"TyreSets packets received            : {lastSessionMetrics.TyreSets.Received,-6} (avg: {lastSessionMetrics.TyreSets.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Lap positions packets received       : {lastSessionMetrics.LapPositions.Received,-6} (avg: {lastSessionMetrics.LapPositions.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Time trial packets received          : {lastSessionMetrics.TimeTrial.Received,-6} (avg: {lastSessionMetrics.TimeTrial.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Lobby info packets received          : {lastSessionMetrics.LobbyInfo.Received,-6} (avg: {lastSessionMetrics.LobbyInfo.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Session history packets received     : {lastSessionMetrics.SessionHistory.Received,-6} (avg: {lastSessionMetrics.SessionHistory.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Car telemetry 2 packets received     : {lastSessionMetrics.CarTelemetry2.Received,-6} (avg: {lastSessionMetrics.CarTelemetry2.AvgProcessingTime:F3}ms)");
                    writer.WriteLine($"Final classification packets received: {lastSessionMetrics.FinalClassification.Received,-6} (avg: {lastSessionMetrics.FinalClassification.AvgProcessingTime:F3}ms)");

                    writer.WriteLine("------------------------------------------------------------------------------------------------------");
                }

                writer.WriteLine($"Timestamp: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff} UTC # Session finished ================================================================================");
            }
        }
    }

    #endregion // Task methods

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        Volatile.Write(ref _isDisposed, true);

        // Close the UDP client before the timers, the pending receive callback still runs once
        var udpClient = _udpClient;

        _udpClient = null;

        udpClient?.Dispose();

        if (_applicationData != null)
        {
            if (_applicationData.TelemetryWriter is TelemetryWriter telemetryWriter)
            {
                telemetryWriter.Dispose();
            }

            _applicationData.TelemetryWriter = null;

            _applicationData.Statistics.SessionChanged -= OnStatisticsSessionChanged;

            _applicationData.LoggerFactory?.Dispose();
            _applicationData.LoggerFactory = null;
        }

        _timeoutTimer?.Dispose();
        _statisticsTimer?.Dispose();

        _packetProcessor?.Dispose();

        _tcpServer?.Stop();
        _tcpServer?.Dispose();
        _tcpServer = null;

        // Complete the channels so the consumers exit once they are drained
        _packetChannel?.Writer.TryComplete();
        _logPacketChannel?.Writer.TryComplete();

        _cts?.Cancel();
        _cts?.Dispose();

        _ctsLog?.Cancel();
        _ctsLog?.Dispose();

        // Drain the background database writer so pending laps are not lost on shutdown
        DatabaseWriter.Shutdown();

        _webHosting?.StopWebHosting();
        _webHosting?.Dispose();
    }

    #endregion // IDisposable
}