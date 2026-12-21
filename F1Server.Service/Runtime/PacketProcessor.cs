using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

using F1Server.Core;
using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.EventArgs;
using F1Server.Core.Observability;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Cache;
using F1Server.Service.Processors;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: InternalsVisibleToAttribute("F1Server.Tests")]

namespace F1Server.Service.Runtime;

/// <summary>
/// Process received packets
/// </summary>
internal class PacketProcessor : IDisposable
{
    #region Fields

    private readonly PacketAnalyzer _packetAnalyzer;
    private readonly ProcessorFactory _processorFactory;
    private readonly ConcurrentQueue<ReceivedPacketData> _queuedPackets;
    private readonly Lock _lockObj = new();
    private readonly F1ServerApplicationData? _appData;
    private bool _waitingForFirstSessionPacket;
    private ulong _currentSessionIdentifier;
    private bool _isNewSession;
    private bool _queuePacketsNow;

    /// <summary>
    /// Number of packets currently held in <see cref="_queuedPackets"/>, maintained to avoid <see cref="ConcurrentQueue{T}.Count"/> in the packet path
    /// </summary>
    private long _queuedPacketCount;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="serviceProvider">A <see cref="IServiceProvider"/> containing the configured services</param>
    /// <param name="useDatabase">Flag using a database</param>
    public PacketProcessor(IServiceProvider serviceProvider, bool useDatabase)
    {
        UseDatabase = useDatabase;

        _packetAnalyzer = serviceProvider.GetRequiredService<PacketAnalyzer>();
        _appData = serviceProvider.GetRequiredService<F1ServerApplicationData>();

        _processorFactory = new ProcessorFactory(serviceProvider);
        _queuedPackets = new ConcurrentQueue<ReceivedPacketData>();

        Logger = _appData.Logger;
    }

    #endregion // Constructors

    #region Events

    /// <summary>
    /// Event raised when a received packet indicates a changed game version or a changed session identifier
    /// </summary>
    public event EventHandler<PacketReceivedEventArgs>? PacketReceived;

    #endregion // Events

    #region Properties

    /// <summary>
    /// Gets the logger instance used for logging messages and events
    /// </summary>
    public ILogger? Logger { get; }

    /// <summary>
    /// Current session runtime information
    /// </summary>
    public SessionRuntimeData? Session { get; private set; }

    /// <summary>
    /// Flag using a database or not
    /// </summary>
    public bool UseDatabase { get; }

    /// <summary>
    /// Last error of the most recent processed packet, <see cref="string.Empty"/> when the packet was processed without an error
    /// </summary>
    public string LastError { get; private set; } = string.Empty;

    /// <summary>
    /// Number of current game
    /// </summary>
    public int CurrentGame { get; private set; }

    /// <summary>
    /// Runtime game information
    /// </summary>
    public LiveGameData CurrentGameInfo { get; private set; } = null!;

    /// <summary>
    /// Number of queued packets
    /// </summary>
    public long QueuedPackets => Interlocked.Read(ref _queuedPacketCount);

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Gets the time stamp of this packet
    /// </summary>
    /// <param name="receivedPacketData">Received packet</param>
    /// <returns>Timestamp</returns>
    public uint GetPacketTimestamp(ReceivedPacketData receivedPacketData)
    {
        uint packetTimestamp = 0;

        try
        {
            if (receivedPacketData.PacketHeader != null)
            {
                packetTimestamp = receivedPacketData.PacketHeader.SessionTimeNum;
            }
        }
        catch (Exception ex)
        {
            Logger?.ErrorGettingPacketTimestamp(ex);
        }

        return packetTimestamp;
    }

    /// <summary>
    /// Analyze data packet
    /// </summary>
    /// <param name="receivedPacketData">Received data</param>
    /// <returns>Status</returns>
    public bool ProcessPacket(ReceivedPacketData receivedPacketData)
    {
        var isProcessed = false;

        // Lock to be sure that all following packtets have the correct game information
        lock (_lockObj)
        {
            try
            {
                LastError = string.Empty;

                if (receivedPacketData.PacketHeader is { IsSupportedGameVersion: false })
                {
                    // Packets of an unsupported game version are ignored without an error
                }
                else if (receivedPacketData.PacketHeader is not null)
                {
                    var raisePacketEvent = false;

                    if (receivedPacketData.PacketHeader.UniqueSessionId != _currentSessionIdentifier)
                    {
                        ReleaseHeldBackPacketsOfPreviousSession();

                        _isNewSession = true;

                        _appData?.IsActiveSession = false;

                        _currentSessionIdentifier = receivedPacketData.PacketHeader.UniqueSessionId;

                        raisePacketEvent = true;
                    }

                    if (CurrentGame != receivedPacketData.PacketHeader.GameVersion)
                    {
                        CurrentGame = receivedPacketData.PacketHeader.GameVersion;

                        CheckGameVersion(CurrentGame, receivedPacketData.PacketHeader.MajorGameVersion, receivedPacketData.PacketHeader.MinorGameVersion);

                        raisePacketEvent = true;
                    }

                    // Raise the event only on game version or session changes to avoid a Task and event argument allocation per packet
                    if (raisePacketEvent)
                    {
                        RaisePacketReceived(receivedPacketData.PacketHeader);
                    }

                    //// The final classification packet should not be the final packet, normally in F1 2021++ a bulk of session history packets will be send after this packet.
                    //// Processing files is slightly different, so the bulk session history can saved before this packet
                    if (_queuePacketsNow == true && receivedPacketData.PacketHeader.PacketType == PacketTypes.FinalClassification)
                    {
                        _queuePacketsNow = false;
                    }

                    isProcessed = InternalProcessPackets(receivedPacketData);
                }
                else
                {
                    RecordRejectedHeader(receivedPacketData);
                }
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();

                Logger?.ErrorProcessingPacket(ex, receivedPacketData.PacketHeader?.PacketType);
            }
        }

        return isProcessed;
    }

    /// <summary>
    /// Returns the packet processor
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <returns>Processor</returns>
    internal BaseProcessor? GetProcessor(PacketHeader packetHeader)
    {
        return _processorFactory.GetProcessor(packetHeader, CurrentGameInfo);
    }

    /// <summary>
    /// Takes over the last exception of a failed processor as last error and counts it in the processing error counter, tagged with the bounded packet type and exception type name
    /// </summary>
    /// <param name="packetType">Packet type</param>
    /// <param name="processor">Failed processor</param>
    internal void RecordProcessorError(PacketTypes packetType, BaseProcessor processor)
    {
        if (string.IsNullOrWhiteSpace(processor.LastException))
        {
            return;
        }

        LastError = processor.LastException;

        _appData?.AppMetrics?.ProcessingErrors.Add(1,
                                                   new KeyValuePair<string, object?>("PacketType", packetType),
                                                   new KeyValuePair<string, object?>("ErrorType", processor.LastExceptionType));
    }

    /// <summary>
    /// Removes a session with everything that references it, stopping at the first failure
    /// </summary>
    /// <param name="dbFactory">Repository factory</param>
    /// <param name="sessionDbId">Database id of the session</param>
    /// <returns>Is the session removed?</returns>
    internal virtual bool RemoveSessionWithDependants(RepositoryFactory dbFactory, long sessionDbId)
    {
        return dbFactory.GetRepository<CarTelemetryRepository>()!.RemoveBySessionId(sessionDbId)
               && dbFactory.GetRepository<LapRepository>()!.RemoveWhere(l => l.SessionId == sessionDbId) >= 0
               && dbFactory.GetRepository<FinalClassificationRepository>()!.RemoveWhere(f => f.SessionId == sessionDbId) >= 0
               && dbFactory.GetRepository<ParticipantRepository>()!.RemoveWhere(p => p.SessionId == sessionDbId) >= 0
               && dbFactory.GetRepository<SessionAttributesRepository>()!.RemoveWhere(a => a.SessionId == sessionDbId) >= 0
               && dbFactory.GetRepository<SessionRepository>()!.Remove(s => s.Id == sessionDbId);
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Is other packettype, no event, no final classification?
    /// </summary>
    /// <param name="packetType">Packet type</param>
    /// <returns>Status</returns>
    private static bool IsOtherPacket(PacketTypes? packetType)
    {
        var isOther = false;

        if (packetType != null)
        {
            isOther = packetType != PacketTypes.Event && packetType != PacketTypes.FinalClassification;
        }

        return isOther;
    }

    /// <summary>
    /// Is other packettype, no event, no final classification?
    /// </summary>
    /// <param name="packetType">Packet type</param>
    /// <returns>Status</returns>
    private static bool IsFinalClassificationPacket(PacketTypes? packetType)
    {
        var isFinal = false;

        if (packetType != null)
        {
            isFinal = packetType == PacketTypes.FinalClassification;
        }

        return isFinal;
    }

    /// <summary>
    /// Update game data
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="majorVersion">Major version</param>
    /// <param name="minorVersion">Minor version</param>
    /// <param name="dbFactory">DbFactory object</param>
    /// <param name="game">Game entity</param>
    /// <returns>Valid?</returns>
    private static bool UpdateGameData(int gameVersion, int majorVersion, int minorVersion, RepositoryFactory dbFactory, GameVersionEntity game)
    {
        return dbFactory.GetRepository<GameVersionRepository>()?.Refresh(g => g.Version == gameVersion,
                                                                         (obj) =>
                                                                         {
                                                                             obj.MajorVersion = majorVersion > game.MajorVersion ? majorVersion : game.MajorVersion;
                                                                             obj.MinorVersion = minorVersion > game.MinorVersion ? minorVersion : game.MinorVersion;
                                                                             obj.LastUsed = DateTime.UtcNow;
                                                                         }) == true;
    }

    /// <summary>
    /// Raises the <see cref="PacketReceived"/> event synchronously so subscriber exceptions are observed and logged
    /// </summary>
    /// <param name="packetHeader">Header of received packet</param>
    private void RaisePacketReceived(PacketHeader packetHeader)
    {
        try
        {
            PacketReceived?.Invoke(this, new PacketReceivedEventArgs(packetHeader));
        }
        catch (Exception ex)
        {
            Logger?.ErrorInPacketReceivedEvent(ex);
        }
    }

    /// <summary>
    /// Logs and counts a rejected packet header using its bounded <see cref="HeaderRejectionCode"/> as the metric dimension,
    /// keeping the untrusted packet details (length, reported game version, exception text) in the log message only
    /// </summary>
    /// <param name="receivedPacketData">Received packet whose header was rejected</param>
    private void RecordRejectedHeader(ReceivedPacketData receivedPacketData)
    {
        LastError = receivedPacketData.HeaderRejectionCode.ToString();

        _appData?.AppMetrics?.ProcessingErrors.Add(1, new KeyValuePair<string, object?>("LastError", receivedPacketData.HeaderRejectionCode.ToString()));

        RecordHeaderParseExceptionIfPresent(receivedPacketData.HeaderParseException);

        Logger?.RejectedPacketHeader(receivedPacketData.HeaderRejectionCode, receivedPacketData.PacketLength, receivedPacketData.ReportedGameVersion);
    }

    /// <summary>
    /// Logs the exception caught while parsing a packet header, if one was recorded
    /// </summary>
    /// <param name="exception">Exception caught while parsing the packet header, or <see langword="null"/> if the header was rejected without an exception</param>
    [ExcludeFromCodeCoverage(Justification = "Defensive fallback: ReceivedPacketData's header parsing is bounds-checked before this exception can occur, so no packet observed in practice reaches this path")]
    private void RecordHeaderParseExceptionIfPresent(Exception? exception)
    {
        if (exception is null)
        {
            return;
        }

        Logger?.ErrorParsingPacketHeader(exception);
    }

    /// <summary>
    /// Takes over the error of the packet analyzer when a packet could not be converted into a data object,
    /// using the bounded packet type as metric dimension and keeping the error text in the log message only
    /// </summary>
    /// <param name="receivedPacketData">Received packet that produced no data object</param>
    private void RecordAnalyzerError(ReceivedPacketData receivedPacketData)
    {
        if (string.IsNullOrWhiteSpace(_packetAnalyzer.LastError))
        {
            // A packet type the reported game version does not support has no transformation, it returns no object and no reason
            return;
        }

        LastError = _packetAnalyzer.LastError;

        _appData?.AppMetrics?.ProcessingErrors.Add(1, new KeyValuePair<string, object?>("PacketType", receivedPacketData.PacketHeader?.PacketType));

        Logger?.AnalyzerError(receivedPacketData.PacketHeader?.PacketType, _packetAnalyzer.LastError);
    }

    /// <summary>
    /// Internal method for processing received packets
    /// </summary>
    /// <param name="receivedPacketData">Received packet data</param>
    /// <returns>Status</returns>
    private bool InternalProcessPackets(ReceivedPacketData receivedPacketData)
    {
        var retValue = false;

        // No more queuing and we have queued packets? Process this queue!
        if (_queuePacketsNow == false && Interlocked.Read(ref _queuedPacketCount) > 0)
        {
            retValue = ProcessQueuedPackets(receivedPacketData);
        }
        else
        {
            if (_queuePacketsNow == true)
            {
                _queuedPackets?.Enqueue(receivedPacketData);

                Interlocked.Increment(ref _queuedPacketCount);
            }
            else
            {
                var isFinished = Session?.CurrentSession?.IsFinished;

                retValue = AnalyzePacket(receivedPacketData);

                // The final classification packet itself is followed by no packet to wait for
                if (Session?.CurrentSession?.IsFinished == true
                    && isFinished == false
                    && Session.GameVersion >= 2021
                    && receivedPacketData.PacketHeader?.PacketType != PacketTypes.FinalClassification)
                {
                    _queuePacketsNow = true;
                }
            }
        }

        return retValue;
    }

    /// <summary>
    /// Process queued packets
    /// </summary>
    /// <param name="receivedPacketData">Received packet data</param>
    /// <returns>Status</returns>
    private bool ProcessQueuedPackets(ReceivedPacketData receivedPacketData)
    {
        // Don't forget to analyze first the actually received packet, this is the final classification packet
        var retValue = AnalyzePacket(receivedPacketData);

        ProcessHeldBackPackets();

        return retValue;
    }

    /// <summary>
    /// Packets held back after the end of the previous session are evaluated against it before a new session starts
    /// </summary>
    private void ReleaseHeldBackPacketsOfPreviousSession()
    {
        if (_queuePacketsNow)
        {
            _queuePacketsNow = false;

            ProcessHeldBackPackets();
        }
    }

    /// <summary>
    /// Evaluates the held back packets in arrival order
    /// </summary>
    private void ProcessHeldBackPackets()
    {
        while (_queuedPackets.IsEmpty == false)
        {
            if (_queuedPackets.TryDequeue(out var queuedPacket))
            {
                Interlocked.Decrement(ref _queuedPacketCount);

                if (queuedPacket.PacketHeader != null)
                {
                    AnalyzePacket(queuedPacket);
                }
            }
        }
    }

    /// <summary>
    /// Analyze the received packet
    /// </summary>
    /// <param name="receivedPacketData">Raw packet data</param>
    /// <returns>Status</returns>
    private bool AnalyzePacket(ReceivedPacketData receivedPacketData)
    {
        var retValue = false;

        try
        {
            var packetData = _packetAnalyzer.GetPacketData(receivedPacketData);

            // Do something with the packet
            if (packetData != null)
            {
                retValue = ProcessPacketInternal(receivedPacketData, packetData);
            }
            else
            {
                RecordAnalyzerError(receivedPacketData);
            }
        }
        catch (Exception ex)
        {
            Logger?.ErrorAnalyzingPacket(ex, receivedPacketData.PacketHeader?.PacketType);

            LastError = ex.ToString();
        }

        return retValue;
    }

    /// <summary>
    /// Process received packet data
    /// </summary>
    /// <param name="packetData">Packet data</param>
    /// <param name="packetContent">Content of packet</param>
    /// <returns>Status</returns>
    private bool ProcessPacketInternal(ReceivedPacketData packetData, object? packetContent)
    {
        var isProcessed = true;

        // Pre-process event packets, because the indicate a new or finished session
        var sessionIsFinished = PreProcessEvents(packetContent as EventData, packetData.PacketHeader?.PacketType);

        // The final classification is stored only for a finished session
        var finishedBeforeProcessing = sessionIsFinished && packetData.PacketHeader?.PacketType == PacketTypes.FinalClassification && Session != null;

        if (finishedBeforeProcessing)
        {
            FinishSession();
        }

        if (packetData.PacketHeader?.PacketType == PacketTypes.FinalClassification && Session != null)
        {
            Session.FinalClassificationReceived = true;
        }

        // Process only packets, if a database is available
        if (UseDatabase && packetData.PacketHeader != null)
        {
            // Waiting for a new session?
            CheckNewSession(packetData.PacketHeader.PacketType, packetContent as SessionData);

            RetryRemovalOfInvalidSession(packetData.PacketHeader.PacketType);

            if (Session != null && (Session.IsRecordable == true || Session.CurrentSession == null))
            {
                isProcessed = ProcessPacket(packetData.PacketHeader, packetContent);
            }

            if (sessionIsFinished && finishedBeforeProcessing == false && Session != null)
            {
                FinishSession();
            }
        }

        return isProcessed;
    }

    /// <summary>
    /// Finishes the current session and announces the change to the session list when it is listed as finished, a session whose removal is due is not finished
    /// </summary>
    private void FinishSession()
    {
        if (Session!.IsInvalidSession)
        {
            return;
        }

        Session.FinishSession();

        if (Session.IsFinished)
        {
            _appData?.InvalidateSessionList();
        }
    }

    /// <summary>
    /// Process packet
    /// </summary>
    /// <param name="packetHeader">Header of received packet</param>
    /// <param name="packetContent">Content of received packet</param>
    /// <returns>Is processed?</returns>
    private bool ProcessPacket(PacketHeader packetHeader, object? packetContent)
    {
        var isProcessed = true;

        try
        {
            var processor = GetProcessor(packetHeader);

            if (processor != null)
            {
                isProcessed = processor.Process(packetContent, Session);

                if (isProcessed == false)
                {
                    RecordProcessorError(packetHeader.PacketType, processor);
                }

                RemoveInvalidSessionFromDatabase();
            }
        }
        catch (Exception ex)
        {
            Logger?.ErrorProcessingPacket(ex, packetHeader.PacketType);

            LastError = ex.ToString();
        }

        if (Session != null && Session.IsInvalidSession == false && _appData?.LiveSessionId == 0 && Session.CurrentSession != null && Session.CurrentSession.DbId != 0)
        {
            _appData.LiveSessionId = Session.CurrentSession.DbId;
            _appData.LiveSessionData = Session.CurrentSession;
        }

        return isProcessed;
    }

    /// <summary>
    /// Process event packets first
    /// </summary>
    /// <param name="eventData">Event data</param>
    /// <param name="packetType">Current packet type</param>
    /// <returns>Session finished?</returns>
    private bool PreProcessEvents(EventData? eventData, PacketTypes? packetType)
    {
        var sessionIsFinished = false;
        var isFinalClassificationPacket = IsFinalClassificationPacket(packetType);
        var isOtherPacket = IsOtherPacket(packetType);

        // Receiving other packets without SSTA event?
        if ((eventData?.IsSessionStart == true || isOtherPacket)
            && _appData?.IsActiveSession == false
            && _isNewSession
            && _waitingForFirstSessionPacket == false)
        {
            _waitingForFirstSessionPacket = true;

            // Last attempt for a previous session whose removal is still due
            RemoveInvalidSessionFromDatabase();

            // A new session resets the last session, because some packets arrive after session is finished
            Session = null;

            using var currentActivity = AppActivity.SrvSource.StartActivity("SessionStart");

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }

        // Receiving a final classification packet without SEND event?
        if ((eventData?.IsSessionEnd == true || isFinalClassificationPacket) && _appData?.IsActiveSession == true)
        {
            sessionIsFinished = true;

            _appData.IsLiveSession = false;
            _appData.IsActiveSession = false;
            _appData.LivePositions = null;

            using var currentActivity = AppActivity.SrvSource.StartActivity("SessionEnd");

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }

        UpdateFlashbacks(eventData);

        return sessionIsFinished;
    }

    /// <summary>
    /// Update usage of flashbacks
    /// </summary>
    /// <param name="eventData">Event data</param>
    private void UpdateFlashbacks(EventData? eventData)
    {
        if (eventData?.IsFlashback == true && Session != null)
        {
            Session.FlashbacksUsed++;

            if (eventData.PacketData?.EventDetails is IEventDataDetails2021 eventDetails21)
            {
                Session.LastFlashbackFrame = eventDetails21.FlashbackFrame;

                _processorFactory.IsResetFrameIdentifier = true;
            }
            else if (eventData.PacketData?.EventDetails is IEventDataDetails2022 eventDetails22)
            {
                // The event details of F1 2023 and newer derive from the F1 2022 event details
                Session.LastFlashbackFrame = eventDetails22.FlashbackFrame;

                _processorFactory.IsResetFrameIdentifier = true;
            }
            else
            {
                Logger?.FlashbackEventWithoutDetails();
            }
        }
    }

    /// <summary>
    /// Check current game version
    /// </summary>
    /// <param name="gameVersion">Game version</param>
    /// <param name="majorVersion">Major game version</param>
    /// <param name="minorVersion">Minor game version</param>
    private void CheckGameVersion(int gameVersion, int majorVersion, int minorVersion)
    {
        if (UseDatabase)
        {
            using var currentActivity = AppActivity.SrvSource.StartActivity(nameof(CheckGameVersion));

            currentActivity?.AddTag("f1.game_name", $"F1 {gameVersion}");
            currentActivity?.AddTag("f1.game_version", $"{majorVersion}.{minorVersion}");

            try
            {
                using (var dbFactory = RepositoryFactory.CreateInstance())
                {
                    var isValid = false;
                    var game = dbFactory.GetRepository<GameVersionRepository>()?.GetQuery()?.FirstOrDefault(g => g.Version == gameVersion);

                    if (game != null)
                    {
                        isValid = UpdateGameData(gameVersion, majorVersion, minorVersion, dbFactory, game);
                    }
                    else
                    {
                        game = new GameVersionEntity
                               {
                                   Version = gameVersion,
                                   Name = $"F1 {gameVersion}",
                                   MajorVersion = majorVersion,
                                   MinorVersion = minorVersion,
                                   LastUsed = DateTime.UtcNow
                               };

                        if (dbFactory.GetRepository<GameVersionRepository>()?.Add(game) == true)
                        {
                            isValid = true;
                        }
                    }

                    if (isValid && (CurrentGameInfo == null || CurrentGameInfo.GameVersion != gameVersion))
                    {
                        CurrentGameInfo = new LiveGameData
                                          {
                                              DbId = game.Id,
                                              GameVersion = game.Version,
                                              LastTimeUsed = game.LastUsed,
                                              MajorVersion = game.MajorVersion,
                                              MinorVersion = game.MinorVersion,
                                              Name = game.Name
                                          };
                    }
                }

                currentActivity?.SetStatus(ActivityStatusCode.Ok);
            }
            catch (Exception ex)
            {
                currentActivity?.SetStatus(ActivityStatusCode.Error, ex.ToString());
                currentActivity?.AddException(ex);

                Logger?.ErrorCheckingGameVersion(ex, gameVersion);
            }
        }
    }

    /// <summary>
    /// Tries a failed removal of an invalid session again with a participants packet
    /// </summary>
    /// <param name="packetType">Type of received packet</param>
    private void RetryRemovalOfInvalidSession(PacketTypes packetType)
    {
        if (packetType == PacketTypes.Participants)
        {
            RemoveInvalidSessionFromDatabase();
        }
    }

    /// <summary>
    /// Removes the session from the database if it is invalid
    /// </summary>
    private void RemoveInvalidSessionFromDatabase()
    {
        if (UseDatabase && Session is { IsInvalidSession: true })
        {
            try
            {
                using (var dbFactory = RepositoryFactory.CreateInstance())
                {
                    // All pending telemetry batches must be written before the telemetry of this session is removed
                    DatabaseWriter.Flush();

                    var isRemoved = RemoveSessionWithDependants(dbFactory, Session.SessionDbId);

                    // Removed?
                    if (isRemoved)
                    {
                        // No data of a removed session may stay in the cache
                        FastestLapPerSessionCache.RemoveSession(Session.SessionDbId);

                        _appData?.InvalidateSessionList();

                        Session = null;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger?.ErrorRemovingInvalidSession(ex, Session?.SessionDbId);
            }

            if (_appData != null)
            {
                _appData.ClearLiveSession();
                _appData.IsLiveSession = false;
            }
        }
    }

    /// <summary>
    /// Is new session?
    /// </summary>
    /// <param name="packetType">Type of received packet</param>
    /// <param name="sessionData">Session data</param>
    private void CheckNewSession(PacketTypes packetType, SessionData? sessionData)
    {
        if (_waitingForFirstSessionPacket == true
            && packetType == PacketTypes.Session
            && sessionData?.IsRecordable == true)
        {
            var trackNumber = sessionData.PacketData?.TrackId ?? -1;

            if (TrackRepositoryCache.GetByTrackNumber(trackNumber) is null)
            {
                // Nothing of the session is evaluated until the session id changes, so the warning is logged once per session code
                Logger?.UnknownTrackSessionNotRecorded(sessionData.PacketHeader.UniqueSessionId, trackNumber);

                _waitingForFirstSessionPacket = false;
                _isNewSession = false;

                return;
            }

            Session = new SessionRuntimeData(CurrentGame, sessionData.SessionId, sessionData.SessionType);

            using var currentActivity = AppActivity.SrvSource.StartActivity("NewSession");

            currentActivity?.AddTag("f1.session_id", sessionData.PacketHeader.UniqueSessionId);

            Logger?.NewSessionStarted(sessionData.PacketHeader.UniqueSessionId);

            _waitingForFirstSessionPacket = false;
            _isNewSession = false;

            if (_appData != null)
            {
                _appData.ClearLiveSession();
                _appData.IsLiveSession = true;
                _appData.IsActiveSession = true;
            }

            currentActivity?.SetStatus(ActivityStatusCode.Ok);
        }
    }

    #endregion // Private methods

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
    /// <param name="disposing">Dispose flag</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _processorFactory?.Dispose();
        }
    }

    #endregion // IDisposable
}