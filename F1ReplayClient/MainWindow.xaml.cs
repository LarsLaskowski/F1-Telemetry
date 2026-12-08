using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Windows;

using F1ReplayClient.Data;

using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Shared;

namespace F1ReplayClient;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window, IDisposable
{
    #region Fields

    private const string AppName = "F1ReplayClient";

    /// <summary>
    /// Minimum interval in milliseconds between two view refreshes while replaying
    /// </summary>
    private const int ViewRefreshIntervalMs = 100;

    /// <summary>
    /// Number of consecutive failed connection attempts after which the replay is stopped
    /// </summary>
    private const int MaxConnectAttemptsInRow = 5;

    private readonly PacketAnalyzer _packetAnalyzer = new();
    private readonly ContextViewData _viewData = new();

    private CancellationTokenSource? _cts;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();

        DataContext = _viewData;

        _viewData.IsEditable = true;

        var cmdArgs = Environment.GetCommandLineArgs();

        var hostArg = Array.Find(cmdArgs, arg => arg.StartsWith("--host=", StringComparison.Ordinal));

        if (string.IsNullOrWhiteSpace(hostArg) == false)
        {
            _viewData.Host = hostArg["--host=".Length..];
        }

        _viewData.Status = "Ready";

        Closed += OnWindowClosed;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Valid folder?
    /// </summary>
    public bool IsValidFolder { get; private set; }

    /// <summary>
    /// Files to analyze
    /// </summary>
    public int FilesToAnalyze { get; private set; }

    /// <summary>
    /// Startable?
    /// </summary>
    public bool IsStartable => IsValidFolder && IsRunning == false;

    /// <summary>
    /// Is running?
    /// </summary>
    public bool IsRunning { get; private set; }

    /// <summary>
    /// Session info from folder found?
    /// </summary>
    public bool HasSessionInfo { get; private set; }

    /// <summary>
    /// List of current files in selected folder
    /// </summary>
    internal List<FileData> CurrentFolderFiles { get; private set; } = [];

    #endregion // Properties

    #region View methods

    /// <summary>
    /// Select folder
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="routedEventArgs">Event arguments</param>
    private void OnButtonClick(object sender, RoutedEventArgs routedEventArgs)
    {
        var dialog = new Ookii.Dialogs.Wpf.VistaFolderBrowserDialog
                     {
                         Multiselect = false,
                         ShowNewFolderButton = false,
                         SelectedPath = _viewData.FilesFolder,
                         Description = "Select a path...",
                         UseDescriptionForTitle = true
                     };

        if (dialog.ShowDialog() == true)
        {
            IsValidFolder = false;
            HasSessionInfo = false;

            var folderPath = dialog.SelectedPath;

            _viewData.SessionId = 0;
            _viewData.SessionType = string.Empty;
            _viewData.FormulaType = string.Empty;
            _viewData.TrackName = string.Empty;
            _viewData.TotalLaps = 0;
            _viewData.Weather = string.Empty;
            _viewData.AiDifficulty = 0;
            _viewData.IsStartable = false;
            _viewData.IsSortable = false;

            _viewData.FilesFolder = folderPath;

            _viewData.Status = "Analyzing path...";

            CurrentFolderFiles.Clear();

            _cts?.Cancel();
            _cts?.Dispose();

            _cts = new CancellationTokenSource();

            Task.Run(() => AnalyzeFolder(folderPath), _cts.Token);
        }
    }

    /// <summary>
    /// Start processing
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="routedEventArgs">Argument</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Critical Code Smell", "S3776:Cognitive Complexity of methods should not be too high", Justification = "Ignore here")]
    private void OnStartClick(object sender, RoutedEventArgs routedEventArgs)
    {
        if (string.IsNullOrWhiteSpace(_viewData.Host) == false)
        {
            if (_viewData.Host.Contains(':'))
            {
                var hostData = _viewData.Host.Split(':');

                if (int.TryParse(hostData[1], out var port))
                {
                    var folderPath = _viewData.FilesFolder;

                    if (string.IsNullOrWhiteSpace(folderPath) == false)
                    {
                        IsRunning = true;

                        _viewData.IsEditable = false;

                        _cts?.Cancel();
                        _cts?.Dispose();

                        _cts = null;

                        _cts = new CancellationTokenSource();

                        _viewData.ProcessedFiles = 0;
                        _viewData.TotalFiles = FilesToAnalyze;

                        Task.Run(() => Replay(hostData[0], port, _cts.Token), _cts.Token);
                    }
                    else
                    {
                        MessageBox.Show("No folder path!", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
                else
                {
                    MessageBox.Show("Invalid port!", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                MessageBox.Show("Invalid host information!", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        else
        {
            MessageBox.Show("No host information!", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Sort packets
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="routedEventArgs">Argument</param>
    private void OnSortClick(object sender, RoutedEventArgs routedEventArgs)
    {
        var folderPath = _viewData.FilesFolder;

        if (string.IsNullOrWhiteSpace(folderPath) == false)
        {
            IsRunning = true;

            _viewData.IsEditable = false;

            _cts?.Cancel();
            _cts?.Dispose();

            _cts = null;

            _cts = new CancellationTokenSource();

            _viewData.ProcessedFiles = 0;
            _viewData.TotalFiles = FilesToAnalyze;

            Task.Run(() => SortPackets(_cts.Token), _cts.Token);
        }
        else
        {
            MessageBox.Show("No folder path!", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Continue packet processing
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="routedEventArgs">Argument</param>
    private void OnContinueClick(object sender, RoutedEventArgs routedEventArgs)
    {
        _viewData.IsPaused = false;
    }

    /// <summary>
    /// Stop processing packets
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="routedEventArgs">Argument</param>
    private void OnStopClick(object sender, RoutedEventArgs routedEventArgs)
    {
        _cts?.Cancel();
    }

    /// <summary>
    /// Release the cancellation token source when the window closes, since WPF does not dispose windows automatically
    /// </summary>
    /// <param name="sender">Sender</param>
    /// <param name="eventArgs">Event arguments</param>
    private void OnWindowClosed(object? sender, EventArgs eventArgs)
    {
        Dispose();
    }

    #endregion // View methods

    #region Methods

    /// <summary>
    /// Analyse folder content
    /// </summary>
    /// <param name="folder">folder</param>
    private void AnalyzeFolder(string folder)
    {
        _viewData.IsEditable = false;

        if (string.IsNullOrWhiteSpace(folder) == false && Directory.Exists(folder))
        {
            CurrentFolderFiles = Directory.EnumerateFiles(folder, "packet-*", SearchOption.AllDirectories)
                                          .Select(obj => new FileData
                                                         {
                                                             FileName = obj,
                                                             FileInfo = new FileInfo(obj)
                                                         })
                                          .OrderBy(f => f.FileInfo.Name)
                                          .ToList();

            if (CurrentFolderFiles.Count > 0)
            {
                var gameVersion = 0;

                IsValidFolder = true;

                _viewData.Status = $"Files found: {CurrentFolderFiles.Count}";

                FilesToAnalyze = CurrentFolderFiles.Count;

                if (HasSessionInfo == false)
                {
                    gameVersion = FileFunctions.GetGameVersionFromFile(CurrentFolderFiles[0].FileName);

                    var sessionDetector = new DetectSessionData(CurrentFolderFiles.Select(f => f.FileName).ToList(), gameVersion);

                    if (sessionDetector.DetectSession() && sessionDetector.SessionData != null)
                    {
                        _viewData.TrackName = sessionDetector.SessionData.TrackName;
                        _viewData.SessionType = sessionDetector.SessionData.SessionType.ToString();
                        _viewData.FormulaType = sessionDetector.SessionData.FormulaType.ToString();
                        _viewData.TotalLaps = sessionDetector.SessionData.TotalLaps;
                        _viewData.SessionId = sessionDetector.SessionData.SessionId;
                        _viewData.Weather = sessionDetector.SessionData.Weather.ToString();
                        _viewData.AiDifficulty = sessionDetector.SessionData.AiDifficulty;
                    }
                }

                _viewData.GameVersion = gameVersion;
            }
        }

        if (CurrentFolderFiles.Count == 0)
        {
            IsValidFolder = false;

            _viewData.Status = "No files found!";

            FilesToAnalyze = 0;
        }

        _viewData.IsStartable = IsValidFolder && _viewData.IsValidHost;
        _viewData.IsSortable = _viewData.GameVersion >= 2023;
        _viewData.IsEditable = true;
    }

    /// <summary>
    /// Replay content of folder
    /// </summary>
    /// <param name="hostName">Hostname</param>
    /// <param name="port">Port</param>
    /// <param name="cancelToken">Cancellation token</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Critical Code Smell", "S3776:Cognitive Complexity of methods should not be too high", Justification = "Ignore here")]
    private void Replay(string hostName, int port, CancellationToken cancelToken)
    {
        _viewData.IsRunning = true;

        Application.Current.Dispatcher.Invoke(_viewData.EventCodes.Clear);

        if (string.IsNullOrWhiteSpace(hostName) == false && port > 0 && CurrentFolderFiles.Count > 0)
        {
            var timeWatch = new Stopwatch();
            var processingWatch = new Stopwatch();
            var viewWatch = new Stopwatch();
            var packetCounters = new PacketViewTypes();
            var timings = new ReplayTimingData();
            var pacer = new RealTimePacer();
            var processedFiles = 0;
            var failedConnectsInRow = 0;
            var sessionFrequency = 0;
            var processingDuration = 0.0D;
            var lastFileDuration = 0.0D;
            var packetType = PacketTypes.Unknown;

            processingWatch.Start();
            viewWatch.Start();

            _viewData.ProcessedFiles = 0;

            // The payload is read behind the length prefix, so the complete frame can be sent with a single write
            var buffer = ArrayPool<byte>.Shared.Rent(sizeof(int) + ConstData.MaxReplayPacketLength);
            var maxPayloadLength = buffer.Length - sizeof(int);

            TcpClient? tcpClient = null;
            NetworkStream? netStream = null;

            try
            {
                foreach (var file in CurrentFolderFiles)
                {
                    var skipPacket = false;

                    timeWatch.Restart();

                    if (cancelToken.IsCancellationRequested)
                    {
                        break;
                    }

                    while (_viewData.IsPaused)
                    {
                        // The pause must not be caught up afterwards
                        pacer.Reset();

                        cancelToken.WaitHandle.WaitOne(25);
                    }

                    // The packet is read in one piece, so the internal buffering of the stream is not needed
                    using (var fs = new FileStream(file.FileName, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan))
                    {
                        var fileLength = (int)file.FileInfo.Length;

                        try
                        {
                            // fileLength must fit the rented buffer behind the length prefix, otherwise ReadExactly would throw
                            if (fileLength > maxPayloadLength)
                            {
                                throw new InvalidDataException($"Packet file '{file.FileName}' ({fileLength} bytes) exceeds the maximum buffer size of {maxPayloadLength} bytes.");
                            }

                            var stepTimestamp = Stopwatch.GetTimestamp();

                            fs.ReadExactly(buffer, sizeof(int), fileLength);

                            timings.ReadTicks += Stopwatch.GetTimestamp() - stepTimestamp;

                            stepTimestamp = Stopwatch.GetTimestamp();

                            var packet = new ReceivedPacketData();

                            packet.SetRawData(buffer.AsSpan(sizeof(int), fileLength).ToArray());

                            packetType = DeterminePacketType(packet, out var eventCode);

                            timings.AnalyzeTicks += Stopwatch.GetTimestamp() - stepTimestamp;

                            if (packetType == PacketTypes.Session)
                            {
                                sessionFrequency++;
                            }

                            if (string.IsNullOrWhiteSpace(eventCode) == false
                                && eventCode != "BUTN")
                            {
                                // BeginInvoke keeps the replay loop running instead of waiting for the dispatcher
                                Application.Current.Dispatcher.BeginInvoke(() => _viewData.EventCodes.Insert(0, eventCode));
                            }

                            PacketTypeToView(packetType, packetCounters);

                            if (_viewData.IgnoreCarPackets
                                && (packetType == PacketTypes.CarSetups
                                    || packetType == PacketTypes.CarDamage
                                    || packetType == PacketTypes.TyreSets
                                    || packetType == PacketTypes.MotionEx
                                    || packetType == PacketTypes.LobbyInfo))
                            {
                                skipPacket = true;
                            }

                            // send data, but never announce a length the server-side framing would reject
                            if (_viewData.SendData
                                && skipPacket == false
                                && fileLength <= ConstData.MaxReplayPacketLength)
                            {
                                if (_viewData.ReplayInRealTime
                                    && packet.PacketHeader is not null)
                                {
                                    var delay = pacer.GetDelay(packet.PacketHeader.SessionTime);

                                    if (delay > TimeSpan.Zero)
                                    {
                                        cancelToken.WaitHandle.WaitOne(delay);
                                    }
                                }
                                else
                                {
                                    // Switching the real time on again during the replay starts a new pace
                                    pacer.Reset();
                                }

                                if (tcpClient == null || tcpClient.Connected == false)
                                {
                                    // An existing but no longer connected client means the server has closed the connection
                                    if (tcpClient != null)
                                    {
                                        timings.ClosedByServer++;
                                    }

                                    netStream?.Dispose();
                                    tcpClient?.Dispose();

                                    netStream = null;
                                    tcpClient = null;

                                    if (Connect(hostName, port, timings, ref tcpClient, ref netStream))
                                    {
                                        failedConnectsInRow = 0;
                                    }
                                    else
                                    {
                                        ++failedConnectsInRow;
                                    }
                                }

                                if (netStream != null)
                                {
                                    // Prefix every packet with its length so the reused connection can be framed on the server side
                                    BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(0, sizeof(int)), fileLength);

                                    stepTimestamp = Stopwatch.GetTimestamp();

                                    // Prefix and payload go out as one write, otherwise every packet costs an additional round trip
                                    netStream.Write(buffer.AsSpan(0, sizeof(int) + fileLength));

                                    timings.SendTicks += Stopwatch.GetTimestamp() - stepTimestamp;
                                }
                            }
                        }
                        catch (Exception ex) when (ex is IOException || ex is SocketException)
                        {
                            // The connection is broken, so it is dropped here and rebuilt with the next packet
                            timings.LastError = ex.Message;

                            netStream?.Dispose();
                            tcpClient?.Dispose();

                            netStream = null;
                            tcpClient = null;
                        }
                        catch (Exception ex)
                        {
                            // A problem with a single packet file must not drop the connection
                            timings.LastError = ex.Message;
                        }
                        finally
                        {
                            fs.Close();
                        }
                    }

                    ++processedFiles;

                    timeWatch.Stop();

                    // A server that cannot be reached would cost a connection timeout for every remaining file
                    if (failedConnectsInRow >= MaxConnectAttemptsInRow)
                    {
                        timings.LastError = $"{timings.LastError} - replay stopped after {failedConnectsInRow} failed connection attempts";

                        UpdateProgressView(processedFiles,
                                           processingDuration,
                                           processingWatch.Elapsed,
                                           packetCounters,
                                           timings);

                        break;
                    }

                    if (skipPacket)
                    {
                        processingDuration += lastFileDuration;
                    }
                    else
                    {
                        processingDuration += timeWatch.Elapsed.TotalMilliseconds;

                        lastFileDuration = timeWatch.Elapsed.TotalMilliseconds;
                    }

                    // Break after special packets?
                    var breakAtPacket = (packetType == PacketTypes.Event && _viewData.BreakAtEventPacket)
                                        || (packetType == PacketTypes.Session && _viewData.BreakAtSessionPacket)
                                        || (packetType == PacketTypes.LapData && _viewData.BreakAtLapDataPacket)
                                        || (packetType == PacketTypes.Participants && _viewData.BreakAtParticipantsPacket)
                                        || (packetType == PacketTypes.FinalClassification && _viewData.BreakAtFinalClassificationPacket)
                                        || (packetType == PacketTypes.SessionHistory && _viewData.BreakAtSessionHistoryPacket)
                                        || (packetType == PacketTypes.CarTelemetry && _viewData.BreakAtCarTelemetryPacket)
                                        || (packetType == PacketTypes.CarTelemetry2 && _viewData.BreakAtCarTelemetry2Packet)
                                        || (packetType == PacketTypes.CarStatus && _viewData.BreakAtCarStatusPacket)
                                        || (packetType == PacketTypes.TimeTrial && _viewData.BreakAtTimeTrialPacket)
                                        || (packetType == PacketTypes.LapPositions && _viewData.BreakAtLapPositionsPacket)
                                        || (packetType == PacketTypes.Motion && _viewData.BreakAtMotionPacket);

                    // Refreshing the view for every single packet floods the dispatcher with change notifications
                    if (breakAtPacket || viewWatch.ElapsedMilliseconds >= ViewRefreshIntervalMs)
                    {
                        UpdateProgressView(processedFiles,
                                           processingDuration,
                                           processingWatch.Elapsed,
                                           packetCounters,
                                           timings);

                        viewWatch.Restart();
                    }

                    if (breakAtPacket)
                    {
                        _viewData.CurrentPacketType = packetType;

                        _viewData.IsPaused = true;
                    }
                    else if (_viewData.CurrentPacketType != PacketTypes.Unknown)
                    {
                        _viewData.CurrentPacketType = PacketTypes.Unknown;
                    }
                }

                netStream?.Dispose();
                tcpClient?.Dispose();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            UpdateProgressView(processedFiles,
                               processingDuration,
                               processingWatch.Elapsed,
                               packetCounters,
                               timings);
        }

        IsRunning = false;

        _viewData.IsRunning = false;
        _viewData.IsPaused = false;
        _viewData.IsEditable = true;
    }

    /// <summary>
    /// Establish the connection to the server and measure the needed time
    /// </summary>
    /// <param name="hostName">Hostname</param>
    /// <param name="port">Port</param>
    /// <param name="timings">Collected timings of the replay</param>
    /// <param name="tcpClient">Created client</param>
    /// <param name="netStream">Stream of the created client</param>
    /// <returns>True if the connection was established, otherwise false</returns>
    private bool Connect(string hostName,
                         int port,
                         ReplayTimingData timings,
                         ref TcpClient? tcpClient,
                         ref NetworkStream? netStream)
    {
        var isConnected = false;

        timings.Connects++;

        var stepTimestamp = Stopwatch.GetTimestamp();

        try
        {
            // Nagle would hold back the small replay frames until the server acknowledges the previous one
            tcpClient = new TcpClient(hostName, port)
                        {
                            NoDelay = true
                        };

            netStream = tcpClient.GetStream();

            isConnected = true;
        }
        catch (Exception ex) when (ex is SocketException || ex is IOException)
        {
            timings.FailedConnects++;
            timings.LastError = ex.Message;

            netStream?.Dispose();
            tcpClient?.Dispose();

            netStream = null;
            tcpClient = null;
        }
        finally
        {
            // A failed connection attempt costs time as well, so it is measured too
            timings.ConnectTicks += Stopwatch.GetTimestamp() - stepTimestamp;
        }

        return isConnected;
    }

    /// <summary>
    /// Order packets
    /// </summary>
    /// <param name="cancelToken">Cancellation token</param>
    private void SortPackets(CancellationToken cancelToken)
    {
        _viewData.IsRunning = true;

        if (CurrentFolderFiles.Count > 0)
        {
            var options = new ParallelOptions()
                          {
                              MaxDegreeOfParallelism = Environment.ProcessorCount
                          };
            var processedFiles = 0;

            _viewData.ProcessedFiles = 0;

            Parallel.ForEach(CurrentFolderFiles,
                             options,
                             (file, state) =>
                             {
                                 if (cancelToken.IsCancellationRequested)
                                 {
                                     state.Break();
                                 }

                                 var buffer = ArrayPool<byte>.Shared.Rent(ConstData.F12023HeaderSize);

                                 using (var fs = new FileStream(file.FileName, FileMode.Open, FileAccess.Read))
                                 {
                                     try
                                     {
                                         fs.ReadExactly(buffer, 0, ConstData.F12023HeaderSize);

                                         var packet = new ReceivedPacketData();

                                         packet.SetRawData(buffer.AsSpan(0, ConstData.F12023HeaderSize).ToArray());

                                         if (packet.PacketHeader is not null)
                                         {
                                             file.SessionTime = packet.PacketHeader.SessionTimeNum;
                                             file.OverallFrameIdentifier = packet.PacketHeader.OverallFrameIdentifier;
                                         }
                                     }
                                     catch (Exception ex)
                                     {
                                         // A malformed or unreadable file must not abort sorting of the remaining files
                                         Debug.WriteLine($"Failed to read sort key from '{file.FileName}': {ex.Message}");
                                     }
                                     finally
                                     {
                                         fs.Close();

                                         ArrayPool<byte>.Shared.Return(buffer);
                                     }
                                 }

                                 var updatedProcessedFiles = Interlocked.Increment(ref processedFiles);

                                 _viewData.ProcessedFiles = updatedProcessedFiles;
                             });

            CurrentFolderFiles = CurrentFolderFiles.OrderBy(f => f.SessionTime).ToList();
        }

        IsRunning = false;

        _viewData.IsRunning = false;
        _viewData.IsPaused = false;
        _viewData.IsEditable = true;
    }

    /// <summary>
    /// Determine type of packet
    /// </summary>
    /// <param name="packetData">Data from file</param>
    /// <param name="eventCode">Event code</param>
    /// <returns>Packet type</returns>
    private PacketTypes DeterminePacketType(ReceivedPacketData packetData, out string eventCode)
    {
        var packetType = PacketTypes.Unknown;

        eventCode = string.Empty;

        if (packetData?.PacketHeader is not null)
        {
            packetType = packetData.PacketHeader.PacketType;

            if (packetType == PacketTypes.Event)
            {
                var packetContent = _packetAnalyzer.GetEventData(packetData.PacketHeader, packetData.PacketRawData);

                if (packetContent is EventData eventData)
                {
                    eventCode = eventData.EventCode;
                }
            }
        }

        return packetType;
    }

    /// <summary>
    /// Count the packet
    /// </summary>
    /// <param name="packetType">Type of packet</param>
    /// <param name="packetCounters">Counters which are transferred to the view in the next refresh</param>
    private void PacketTypeToView(PacketTypes packetType, PacketViewTypes packetCounters)
    {
        switch (packetType)
        {
            case PacketTypes.Motion:
                packetCounters.Motion++;
                break;

            case PacketTypes.Session:
                packetCounters.Session++;
                break;

            case PacketTypes.LapData:
                packetCounters.LapData++;
                break;

            case PacketTypes.Event:
                packetCounters.Event++;
                break;

            case PacketTypes.Participants:
                packetCounters.Participants++;
                break;

            case PacketTypes.CarSetups:
                packetCounters.CarSetups++;
                break;

            case PacketTypes.CarTelemetry:
                packetCounters.CarTelemetry++;
                break;

            case PacketTypes.CarTelemetry2:
                packetCounters.CarTelemetry2++;
                break;

            case PacketTypes.CarStatus:
                packetCounters.CarStatus++;
                break;

            case PacketTypes.CarDamage:
                packetCounters.CarDamage++;
                break;

            case PacketTypes.FinalClassification:
                packetCounters.FinalClassification++;
                break;

            case PacketTypes.LobbyInfo:
                packetCounters.LobbyInfo++;
                break;

            case PacketTypes.SessionHistory:
                packetCounters.SessionHistory++;
                break;

            case PacketTypes.TyreSets:
                packetCounters.TyreSets++;
                break;

            case PacketTypes.MotionEx:
                packetCounters.MotionEx++;
                break;

            case PacketTypes.TimeTrial:
                packetCounters.TimeTrial++;
                break;

            case PacketTypes.LapPositions:
                packetCounters.LapPositions++;
                break;

            default:
                packetCounters.Unknown++;
                break;
        }
    }

    /// <summary>
    /// Transfer the current replay progress to the view
    /// </summary>
    /// <param name="processedFiles">Number of processed files</param>
    /// <param name="processingDuration">Accumulated processing duration of all files in milliseconds</param>
    /// <param name="elapsed">Elapsed time since the replay was started</param>
    /// <param name="packetCounters">Counted packet types</param>
    /// <param name="timings">Collected timings of the replay</param>
    private void UpdateProgressView(int processedFiles,
                                    double processingDuration,
                                    TimeSpan elapsed,
                                    PacketViewTypes packetCounters,
                                    ReplayTimingData timings)
    {
        _viewData.ProcessedFiles = processedFiles;

        _viewData.Status = timings.CreateStatusText(processedFiles, elapsed);

        if (processedFiles > 0)
        {
            _viewData.TimeEstimated = TimeSpan.FromMilliseconds(CurrentFolderFiles.Count * (processingDuration / processedFiles)).ToString(@"hh\:mm\:ss\.fff");
        }

        _viewData.TimeDuration = elapsed.ToString(@"hh\:mm\:ss\.fff");

        _viewData.PacketViewTypes.CopyFrom(packetCounters);
    }

    #endregion // Methods

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Internal dispose method
    /// </summary>
    /// <param name="disposing">Dispose now?</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();

            _cts?.Dispose();

            _cts = null;
        }
    }

    #endregion // IDisposable
}