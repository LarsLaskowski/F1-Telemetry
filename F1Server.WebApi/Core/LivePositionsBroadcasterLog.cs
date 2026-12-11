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

    /// <summary>
    /// Logs the subscribers skipped because their previous send is still pending
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="skippedCount">Number of skipped subscribers</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Skipped the live positions snapshot for {SkippedCount} subscribers whose previous send is still pending.")]
    public static partial void LivePositionsSnapshotSkipped(this ILogger logger, int skippedCount);

    #endregion // Methods
}