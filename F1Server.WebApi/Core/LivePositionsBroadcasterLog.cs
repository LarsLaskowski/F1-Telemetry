namespace F1Server.WebApi.Core;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="LivePositionsBroadcaster"/>
/// </summary>
internal static partial class LivePositionsBroadcasterLog
{
    #region Methods

    /// <summary>
    /// Logs a failed broadcast of the live positions
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception of the failed broadcast</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Failed to broadcast the live positions via SignalR.")]
    public static partial void LivePositionsBroadcastFailed(this ILogger logger, Exception exception);

    #endregion // Methods
}