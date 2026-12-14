using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="SessionHistoryProcessor"/>
/// </summary>
internal static partial class SessionHistoryProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "SessionHistoryProcessor created.")]
    public static partial void SessionHistoryProcessorCreated(this ILogger logger);

    /// <summary>
    /// Logs an error while processing a session history packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error processing SessionHistory packet!")]
    public static partial void ErrorProcessingSessionHistoryPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a packet whose data object or session is not valid
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="processor">Name of the processor</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Unexpected data object or session not valid (processor: {Processor})!")]
    public static partial void UnexpectedDataObject(this ILogger logger, string processor);

    #endregion // Methods
}