using System.Globalization;

using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Service.Tracks;

/// <summary>
/// Business logic of the tracks - reads the known tracks with the number of their sessions and the data of a single
/// track
/// </summary>
public class TrackService
{
    #region Methods

    /// <summary>
    /// Loads the known tracks with the information whether they were already driven and how many sessions they carry
    /// </summary>
    /// <returns>Tracks ordered by their database id</returns>
    public async Task<List<TrackViewData>?> GetTracksAsync()
    {
        List<TrackViewData>? tracks = [];

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            var uniqueSessionTracks = sessionQuery == null
                                          ? null
                                          : await sessionQuery.Select(s => s.TrackId)
                                                              .Distinct()
                                                              .ToListAsync()
                                                              .ConfigureAwait(false);

            var trackIdsWithShape = await LoadTrackIdsWithShapeAsync(dbFactory).ConfigureAwait(false);

            var trackQuery = dbFactory.GetRepository<TrackRepository>()?.GetQuery();

            if (trackQuery != null)
            {
                tracks = await trackQuery.OrderBy(t => t.Id)
                                         .Select(obj => new TrackViewData
                                                        {
                                                            TrackId = obj.Id,
                                                            TrackNumber = obj.TrackNumber,
                                                            TrackName = obj.Name,
                                                            HasSession = uniqueSessionTracks != null && uniqueSessionTracks.Contains(obj.Id),
                                                            HasShape = trackIdsWithShape.Contains(obj.Id),
                                                            Sessions = sessionQuery != null ? sessionQuery.Count(s => s.TrackId == obj.Id) : 0,
                                                            ReferenceLapTime = TimeSpan.FromMilliseconds(obj.LapReferenceTime, 0).ToString(@"mm\:ss\.fff", CultureInfo.InvariantCulture)
                                                        })
                                         .ToListAsync()
                                         .ConfigureAwait(false);
            }
        }

        return tracks;
    }

    /// <summary>
    /// Loads the data of a single track; the fields filled only in the track list (<c>HasSession</c>, <c>Sessions</c>,
    /// <c>ReferenceLapTime</c> and <c>HasShape</c>) keep their defaults
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <returns>Track data, or <see langword="null"/> when the track is unknown</returns>
    public async Task<TrackViewData?> GetTrackAsync(long trackId)
    {
        TrackViewData? trackData = null;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var trackQuery = dbFactory.GetRepository<TrackRepository>()?.GetQuery();

            var track = trackQuery == null
                            ? null
                            : await trackQuery.FirstOrDefaultAsync(t => t.Id == trackId)
                                              .ConfigureAwait(false);

            if (track != null)
            {
                trackData = new TrackViewData
                            {
                                TrackId = track.Id,
                                TrackName = track.Name,
                                TrackNumber = track.TrackNumber
                            };
            }
        }

        return trackData;
    }

    /// <summary>
    /// Loads the learned shape of a track for a game version
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>Points of the closed track outline ordered from the start/finish line, or <see langword="null"/> when no shape was learned yet</returns>
    public async Task<List<TrackShapePointData>?> GetTrackShapeAsync(long trackId, long gameVersionId)
    {
        List<TrackShapePointData>? points = null;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var shapeQuery = dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery();

            var shape = shapeQuery == null
                            ? null
                            : await shapeQuery.Include(s => s.Points)
                                              .FirstOrDefaultAsync(s => s.TrackId == trackId && s.GameVersionId == gameVersionId)
                                              .ConfigureAwait(false);

            if (shape != null)
            {
                points = ToPointData(shape);
            }
        }

        return points;
    }

    /// <summary>
    /// Loads the learned shape of a track of the most recent game version with a learned shape, the world coordinates
    /// may change between game releases, so the newest outline is the best match for the current game
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <returns>Points of the closed track outline ordered from the start/finish line, or <see langword="null"/> when no shape was learned yet</returns>
    public async Task<List<TrackShapePointData>?> GetLatestTrackShapeAsync(long trackId)
    {
        List<TrackShapePointData>? points = null;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var shapeQuery = dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery();
            var gameVersionQuery = dbFactory.GetRepository<GameVersionRepository>()?.GetQuery();

            var gameVersionIds = shapeQuery == null
                                     ? []
                                     : await shapeQuery.Where(s => s.TrackId == trackId)
                                                       .Select(s => s.GameVersionId)
                                                       .ToListAsync()
                                                       .ConfigureAwait(false);

            if (gameVersionIds.Count > 0 && shapeQuery != null)
            {
                var gameVersions = gameVersionQuery == null
                                       ? []
                                       : await gameVersionQuery.Where(g => gameVersionIds.Contains(g.Id))
                                                               .ToListAsync()
                                                               .ConfigureAwait(false);

                // Shapes of an unknown game version are only used when no shape of a known game version exists
                var latestGameVersionId = gameVersions.OrderByDescending(g => g.Version)
                                                      .Select(g => (long?)g.Id)
                                                      .FirstOrDefault()
                                              ?? gameVersionIds.Max();

                var shape = await shapeQuery.Include(s => s.Points)
                                            .FirstOrDefaultAsync(s => s.TrackId == trackId && s.GameVersionId == latestGameVersionId)
                                            .ConfigureAwait(false);

                if (shape != null)
                {
                    points = ToPointData(shape);
                }
            }
        }

        return points;
    }

    /// <summary>
    /// Deletes the learned shape of a track for a game version, the shape is learned again by the next session
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>Number of removed shapes, 0 if none existed, -1 if the deletion failed</returns>
    public virtual async Task<int> DeleteTrackShapeAsync(long trackId, long gameVersionId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var shapeRepository = dbFactory.GetRepository<TrackShapeRepository>();

            if (shapeRepository is null)
            {
                return -1;
            }

            // The points are removed by the foreign key cascade of the same statement
            return await shapeRepository.RemoveWhereAsync(s => s.TrackId == trackId && s.GameVersionId == gameVersionId).ConfigureAwait(false);
        }
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Loads the database ids of the tracks with a stored shape of any game version
    /// </summary>
    /// <param name="dbFactory">Repository factory of the current unit of work</param>
    /// <returns>Distinct track ids, empty when the shape repository is missing</returns>
    private static async Task<List<long>> LoadTrackIdsWithShapeAsync(RepositoryFactory dbFactory)
    {
        var shapeQuery = dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery();

        if (shapeQuery == null)
        {
            return [];
        }

        return await shapeQuery.Select(s => s.TrackId)
                               .Distinct()
                               .ToListAsync()
                               .ConfigureAwait(false);
    }

    /// <summary>
    /// Converts the points of a stored shape
    /// </summary>
    /// <param name="shape">Stored shape with its points</param>
    /// <returns>Points ordered from the start/finish line</returns>
    private static List<TrackShapePointData> ToPointData(TrackShapeEntity shape)
    {
        return [
                   .. shape.Points
                           .OrderBy(p => p.PointIndex)
                           .Select(p => new TrackShapePointData
                                        {
                                            PointIndex = p.PointIndex,
                                            LapDistance = p.LapDistance,
                                            PositionX = p.PositionX,
                                            PositionY = p.PositionY,
                                            PositionZ = p.PositionZ
                                        })
               ];
    }

    #endregion // Private methods
}