namespace F1Server.WebApi.Controllers;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="LiveSessionController"/>
/// </summary>
internal static partial class LiveSessionControllerLog
{
    #region Methods

    /// <summary>
    /// Logs a call of the live session controller
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Live session controller...")]
    public static partial void LiveSessionRequested(this ILogger logger);

    /// <summary>
    /// Logs a faulted SignalR broadcast
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception of the faulted broadcast</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Failed to broadcast live session update via SignalR.")]
    public static partial void BroadcastFailed(this ILogger logger, Exception? exception);

    #endregion // Methods
}