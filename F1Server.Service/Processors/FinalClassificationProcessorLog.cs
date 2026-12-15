using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="FinalClassificationProcessor"/>
/// </summary>
internal static partial class FinalClassificationProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "FinalClassificationProcessor created.")]
    public static partial void FinalClassificationProcessorCreated(this ILogger logger);

    /// <summary>
    /// Logs an error while processing the final classification data of a car
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    /// <param name="carIndex">Index of the car</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error processing final classification data for car index {CarIndex}.")]
    public static partial void ErrorProcessingFinalClassificationData(this ILogger logger, Exception exception, ushort carIndex);

    /// <summary>
    /// Logs an error while processing a final classification packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error processing final classification packet!")]
    public static partial void ErrorProcessingFinalClassificationPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a warning about an unexpected data object or an invalid session
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="processor">Name of the processor</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Unexpected data object or session not valid (processor: {Processor})!")]
    public static partial void UnexpectedFinalClassificationDataOrInvalidSession(this ILogger logger, string processor);

    #endregion // Methods
}