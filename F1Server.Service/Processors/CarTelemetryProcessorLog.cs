using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="CarTelemetryProcessor"/>
/// </summary>
internal static partial class CarTelemetryProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "CarTelemetryProcessor created.")]
    public static partial void CarTelemetryProcessorCreated(this ILogger logger);

    /// <summary>
    /// Logs an error while analyzing the telemetry data of a car
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    /// <param name="carNumber">Number of the car</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error while analyzing telemetry data for car number {CarNumber}.")]
    public static partial void ErrorAnalyzingCarTelemetryData(this ILogger logger, Exception exception, int carNumber);

    /// <summary>
    /// Logs an error while processing a CarTelemetry packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error processing CarTelemetry packet!")]
    public static partial void ErrorProcessingCarTelemetryPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a warning about an unexpected data object or an invalid session
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="processor">Name of the processor</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Unexpected data object or session not valid (processor: {Processor})!")]
    public static partial void UnexpectedCarTelemetryDataOrInvalidSession(this ILogger logger, string processor);

    #endregion // Methods
}