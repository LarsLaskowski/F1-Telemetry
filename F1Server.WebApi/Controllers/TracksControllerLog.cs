namespace F1Server.WebApi.Controllers;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="TracksController"/>
/// </summary>
internal static partial class TracksControllerLog
{
    #region Methods

    /// <summary>
    /// Logs the start of the track loading
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Tracks loading...")]
    public static partial void LoadingTracks(this ILogger logger);

    /// <summary>
    /// Logs the number of loaded tracks
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="tracksLoaded">Number of loaded tracks</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Tracks loaded ({TracksLoaded}).")]
    public static partial void TracksLoaded(this ILogger logger, int? tracksLoaded);

    /// <summary>
    /// Logs the start of the loading of a single track
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Id of the track</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Track loading ({TrackId})...")]
    public static partial void LoadingTrack(this ILogger logger, long trackId);

    /// <summary>
    /// Logs whether a single track was loaded
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackLoaded">Track loaded?</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Track loaded ({TrackLoaded}).")]
    public static partial void TrackLoaded(this ILogger logger, bool trackLoaded);

    /// <summary>
    /// Logs the start of the loading of a track shape
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Id of the track</param>
    /// <param name="gameVersionId">Id of the game version</param>
    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Track shape loading ({TrackId}, game version {GameVersionId})...")]
    public static partial void LoadingTrackShape(this ILogger logger, long trackId, long gameVersionId);

    /// <summary>
    /// Logs the number of loaded points of a track shape
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="pointsLoaded">Number of loaded points, 0 if no shape was learned yet</param>
    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Track shape loaded ({PointsLoaded} points).")]
    public static partial void TrackShapeLoaded(this ILogger logger, int pointsLoaded);

    /// <summary>
    /// Logs the start of the loading of the most recent track shape
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Id of the track</param>
    [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "Latest track shape loading ({TrackId})...")]
    public static partial void LoadingLatestTrackShape(this ILogger logger, long trackId);

    /// <summary>
    /// Logs the start of the deletion of a track shape
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="trackId">Id of the track</param>
    /// <param name="gameVersionId">Id of the game version</param>
    [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Track shape deleting ({TrackId}, game version {GameVersionId})...")]
    public static partial void DeletingTrackShape(this ILogger logger, long trackId, long gameVersionId);

    /// <summary>
    /// Logs the number of deleted track shapes
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="deletedShapes">Number of deleted shapes</param>
    [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Track shape deleted ({DeletedShapes}).")]
    public static partial void TrackShapeDeleted(this ILogger logger, int deletedShapes);

    #endregion // Methods
}