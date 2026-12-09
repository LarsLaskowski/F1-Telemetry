namespace F1Server.WebApi.Controllers;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="ServerHealthController"/>
/// </summary>
internal static partial class ServerHealthControllerLog
{
    #region Methods

    /// <summary>
    /// Logs the database not being initialized
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Database is not initialized!")]
    public static partial void DatabaseNotInitialized(this ILogger logger);

    /// <summary>
    /// Logs the server not receiving data
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Server is not receiving data!")]
    public static partial void ServerNotReceiving(this ILogger logger);

    /// <summary>
    /// Logs the telemetry writer not being available
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Telemetry writer is not available!")]
    public static partial void TelemetryWriterNotAvailable(this ILogger logger);

    /// <summary>
    /// Logs the telemetry writer not being ready to receive data
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Telemetry writer is not ready to receive data!")]
    public static partial void TelemetryWriterNotReady(this ILogger logger);

    /// <summary>
    /// Logs the application metrics not being initialized
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Application metrics are not initialized!")]
    public static partial void MetricsNotInitialized(this ILogger logger);

    /// <summary>
    /// Logs a metrics check without application data
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Application data is not available for metrics check!")]
    public static partial void MetricsCheckWithoutApplicationData(this ILogger logger);

    /// <summary>
    /// Logs the activity source having no listeners
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "No listeners are attached to the activity source.")]
    public static partial void NoActivitySourceListeners(this ILogger logger);

    /// <summary>
    /// Logs no logger factory being configured for logging
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "No logger factory is configured for logging.")]
    public static partial void NoLoggerFactory(this ILogger logger);

    #endregion // Methods
}