using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="SessionProcessor"/>
/// </summary>
internal static partial class SessionProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "SessionProcessor created.")]
    public static partial void SessionProcessorCreated(this ILogger logger);

    /// <summary>
    /// Logs an error while clearing the data of the previous session
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    /// <param name="sessionId">Database id of the session</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error clearing previous session data for session {SessionId}.")]
    public static partial void ErrorClearingPreviousSessionData(this ILogger logger, Exception exception, long sessionId);

    /// <summary>
    /// Logs an error while processing a Session packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error processing Session packet!")]
    public static partial void ErrorProcessingSessionPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a warning about an unexpected data object or an invalid session
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="processor">Name of the processor</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Unexpected data object or session not valid (processor: {Processor})!")]
    public static partial void UnexpectedSessionDataOrInvalidSession(this ILogger logger, string processor);

    #endregion // Methods
}