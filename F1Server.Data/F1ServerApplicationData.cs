using F1Server.Core.Interfaces;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Data;

/// <summary>
/// Application data
/// </summary>
public sealed class F1ServerApplicationData
{
    #region Fields

    /// <summary>
    /// Change counter of the session list, accessed only through <see cref="Interlocked"/>
    /// </summary>
#pragma warning disable CS0649, IDE0044, IDE0032 // Skeleton: removed with the implementation
    private long _sessionListVersion;
#pragma warning restore CS0649, IDE0044, IDE0032 // Skeleton: removed with the implementation

    #endregion // Fields

    #region Properties

    /// <summary>
    /// Statistics
    /// </summary>
    public TelemetryStatistics Statistics { get; } = new TelemetryStatistics();

    /// <summary>
    /// Gets or sets the telemetry writer used to record and send telemetry data
    /// </summary>
    public ITelemetryWriter? TelemetryWriter { get; set; }

    /// <summary>
    /// Gets or sets the application metrics used to monitor and track performance data
    /// </summary>
    public IAppMetrics? AppMetrics { get; set; }

    /// <summary>
    /// Logger factory for creating loggers
    /// </summary>
    public ILoggerFactory? LoggerFactory { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether tracing is configured
    /// </summary>
    public bool IsTracingConfigured { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether metrics are configured
    /// </summary>
    public bool IsMetricsConfigured { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether logging is configured
    /// </summary>
    public bool IsLoggingConfigured { get; set; }

    /// <summary>
    /// Gets or sets the logger used to record diagnostic and operational messages
    /// </summary>
    public ILogger Logger { get; set; } = NullLogger.Instance;

    /// <summary>
    /// Is a live recording session running?
    /// </summary>
    public bool IsLiveSession { get; set; }

    /// <summary>
    /// Id of live session
    /// </summary>
    public long LiveSessionId { get; set; }

    /// <summary>
    /// Live session data
    /// </summary>
    public ILiveSessionData? LiveSessionData { get; set; }

    /// <summary>
    /// Latest snapshot of the live positions of all cars, <see langword="null"/> without a live session
    /// </summary>
    public LivePositionsData? LivePositions { get; set; }

    /// <summary>
    /// Receiving data?
    /// </summary>
    public bool IsReceiving { get; set; }

    /// <summary>
    /// Active session?
    /// </summary>
    public bool IsActiveSession { get; set; }

    /// <summary>
    /// Gets the change counter of the session list, which grows with every change of the listed sessions
    /// </summary>
    public long SessionListVersion => Interlocked.Read(ref _sessionListVersion);

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Announces a change of the session list by incrementing <see cref="SessionListVersion"/>
    /// </summary>
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public void InvalidateSessionList()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    /// <summary>
    /// Clears the live session id, the live session data and the live positions
    /// </summary>
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public void ClearLiveSession()
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Methods
}