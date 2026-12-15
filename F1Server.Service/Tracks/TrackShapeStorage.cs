using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;

namespace F1Server.Service.Tracks;

/// <summary>
/// Reads and writes learned track shapes through the <see cref="TrackShapeRepository"/>
/// </summary>
internal static class TrackShapeStorage
{
    #region Methods

    /// <summary>
    /// Checks whether a shape of the track is already stored for the game version
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns><see langword="true"/> if a shape exists</returns>
    public static bool ExistsShape(RepositoryFactory dbFactory, long trackDbId, long gameVersionDbId)
    {
        return dbFactory.GetRepository<TrackShapeRepository>()
                        ?.GetQuery(true)
                        ?.Any(shape => shape.TrackId == trackDbId && shape.GameVersionId == gameVersionDbId) == true;
    }

    /// <summary>
    /// Builds the shape entity of the recorder without touching the database
    /// </summary>
    /// <param name="recorder">Recorder with a complete shape</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns>The shape entity, or <see langword="null"/> if the recorder holds no complete shape</returns>
    public static TrackShapeEntity? CreateShape(TrackShapeRecorder recorder, long gameVersionDbId)
    {
        var points = recorder.Builder.Build();

        if (points is null)
        {
            return null;
        }

        var shape = new TrackShapeEntity
                    {
                        TrackId = recorder.TrackDbId,
                        GameVersionId = gameVersionDbId,
                        TrackLength = recorder.Builder.TrackLength,
                        PointSpacing = recorder.Builder.PointSpacing,
                        SampleCount = recorder.Builder.SampleCount,
                        CreationTimestamp = DateTime.UtcNow
                    };

        foreach (var point in points)
        {
            shape.Points.Add(new TrackShapePointEntity
                             {
                                 PointIndex = point.PointIndex,
                                 LapDistance = point.LapDistance,
                                 PositionX = point.PositionX,
                                 PositionY = point.PositionY,
                                 PositionZ = point.PositionZ
                             });
        }

        return shape;
    }

    /// <summary>
    /// Stores the shape, if no shape of the track exists for the game version yet
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="shape">Shape entity to store</param>
    /// <returns><see langword="true"/> if the shape was stored</returns>
    public static bool StoreShape(RepositoryFactory dbFactory, TrackShapeEntity shape)
    {
        if (ExistsShape(dbFactory, shape.TrackId, shape.GameVersionId))
        {
            return false;
        }

        return dbFactory.GetRepository<TrackShapeRepository>()?.Add(shape) == true;
    }

    /// <summary>
    /// Stores the learned shape of the recorder, if no shape of the track exists for the game version yet
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="recorder">Recorder with a complete shape</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    /// <returns><see langword="true"/> if the shape was stored</returns>
    public static bool StoreShape(RepositoryFactory dbFactory, TrackShapeRecorder recorder, long gameVersionDbId)
    {
        var shape = CreateShape(recorder, gameVersionDbId);

        return shape is not null && StoreShape(dbFactory, shape);
    }

    #endregion // Methods
}