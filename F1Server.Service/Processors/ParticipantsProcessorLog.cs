using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="ParticipantsProcessor"/>
/// </summary>
internal static partial class ParticipantsProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "ParticipantsProcessor created.")]
    public static partial void ParticipantsProcessorCreated(this ILogger logger);

    /// <summary>
    /// Logs an error while processing a Participants packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error processing Participants packet!")]
    public static partial void ErrorProcessingParticipantsPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a warning about an unexpected data object or an invalid session
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="processor">Name of the processor</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Unexpected data object or session not valid (processor: {Processor})!")]
    public static partial void UnexpectedParticipantsDataOrInvalidSession(this ILogger logger, string processor);

    #endregion // Methods
}