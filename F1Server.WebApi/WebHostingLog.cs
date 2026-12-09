using Microsoft.Extensions.Logging;

namespace F1Server.WebApi;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="WebHosting"/>
/// </summary>
internal static partial class WebHostingLog
{
    #region Methods

    /// <summary>
    /// Logs a failed start of the web application host
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error starting the web application host!")]
    public static partial void WebApplicationStartFailed(this ILogger logger, Exception? exception);

    /// <summary>
    /// Logs a failed initialization of the fastest lap per session cache
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error initializing the fastest lap per session cache!")]
    public static partial void FastestLapCacheInitializationFailed(this ILogger logger, Exception? exception);

    #endregion // Methods
}