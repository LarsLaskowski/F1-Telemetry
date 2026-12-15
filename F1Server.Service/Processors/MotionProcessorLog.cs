using Microsoft.Extensions.Logging;

namespace F1Server.Service.Processors;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="MotionProcessor"/>
/// </summary>
internal static partial class MotionProcessorLog
{
    #region Methods

    /// <summary>
    /// Logs a stored track shape
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Database id of the track</param>
    /// <param name="sampleCount">Number of positions the shape was learned from</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Track shape of track {TrackId} learned from {SampleCount} positions.")]
    public static partial void TrackShapeStored(this ILogger logger, long trackId, int sampleCount);

    /// <summary>
    /// Logs a track shape that could not be stored
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Database id of the track</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Track shape of track {TrackId} was not stored.")]
    public static partial void TrackShapeNotStored(this ILogger logger, long trackId);

    /// <summary>
    /// Logs an error while processing a motion packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error processing Motion packet!")]
    public static partial void ErrorProcessingMotionPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs that the processor was created
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "MotionProcessor created.")]
    public static partial void MotionProcessorCreated(this ILogger logger);

    #endregion // Methods
}