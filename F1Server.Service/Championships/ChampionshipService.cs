using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Sessions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace F1Server.Service.Championships;

/// <summary>
/// Business logic of the championships - reads the championships with their tracks and points, creates new
/// championships and assigns finished sessions to the track of a running championship
/// </summary>
public class ChampionshipService
{
    #region Constants

    /// <summary>
    /// Minimum number of tracks a new championship has to be created with
    /// </summary>
    private const int MinimumTrackCount = 6;

    /// <summary>
    /// Maximum number of tracks a new championship can be created with
    /// </summary>
    private const int MaximumTrackCount = 64;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Logging interface
    /// </summary>
    private readonly ILogger<ChampionshipService> _logger;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="logger">Logging interface</param>
    public ChampionshipService(ILogger<ChampionshipService> logger)
    {
        _logger = logger;
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Loads all championships with their tracks, the grid positions of the human controlled participant and the
    /// points awarded for those positions
    /// </summary>
    /// <returns>Championships ordered by their game version and their id</returns>
    public static async Task<List<ChampionshipViewData>> GetChampionshipsAsync()
    {
        List<ChampionshipViewData> championships = [];

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();

            var dbChampionships = championshipQuery == null
                                      ? null
                                      : await championshipQuery.OrderBy(c => c.GameVersionId)
                                                               .ThenBy(c => c.Id)
                                                               .ToListAsync()
                                                               .ConfigureAwait(false);

            if (dbChampionships?.Count > 0)
            {
                var championshipTracks = await LoadChampionshipTracksAsync(dbFactory, dbChampionships).ConfigureAwait(false);
                var sessionIds = CollectSessionIds(championshipTracks);
                var gridPositions = await LoadGridPositionsAsync(dbFactory, sessionIds).ConfigureAwait(false);
                var difficulties = await LoadDifficultiesAsync(dbFactory, sessionIds).ConfigureAwait(false);

                foreach (var dbChampionship in dbChampionships)
                {
                    var championshipData = new ChampionshipViewData
                                           {
                                               ChampionshipId = dbChampionship.Id,
                                               GameVersionId = dbChampionship.GameVersionId,
                                               GameVersionName = dbChampionship.GameVersion.Name,
                                               GameVersionYear = dbChampionship.GameVersion.Version,
                                               Number = dbChampionship.Number,
                                               Mode = dbChampionship.Mode
                                           };

                    LoadTracks(championshipData, championshipTracks, gridPositions, difficulties);

                    championships.Add(championshipData);
                }
            }
        }

        return championships;
    }

    /// <summary>
    /// Determines the running championship the given session belongs to
    /// </summary>
    /// <param name="sessionId">Id of session</param>
    /// <returns>Id of the running championship of the session, or 0 if the session is not part of one</returns>
    public static async Task<long> GetActiveChampionshipIdAsync(long sessionId)
    {
        var activeChampionship = 0L;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            var sessionData = sessionQuery == null
                                  ? null
                                  : await sessionQuery.Where(s => s.Id == sessionId)
                                                      .Select(s => new SessionBaseData
                                                                   {
                                                                       SessionId = s.Id,
                                                                       SessionType = s.SessionType,
                                                                       GameVersionId = s.GameVersionId,
                                                                       TrackId = s.TrackId,
                                                                       FormulaType = s.FormulaType
                                                                   })
                                                      .FirstOrDefaultAsync()
                                                      .ConfigureAwait(false);

            if (sessionData != null && IsSessionEligible(sessionData))
            {
                var championship = await FindRunningChampionshipAsync(dbFactory, sessionData.GameVersionId).ConfigureAwait(false);

                if (championship != null)
                {
                    var trackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

                    var track = trackQuery == null
                                    ? null
                                    : await trackQuery.FirstOrDefaultAsync(t => t.TrackId == sessionData.TrackId
                                                                                && t.ChampionshipId == championship.Id)
                                                      .ConfigureAwait(false);

                    if (track != null)
                    {
                        activeChampionship = championship.Id;
                    }
                }
            }
        }

        return activeChampionship;
    }

    /// <summary>
    /// Is the given session assigned to the track of the given championship?
    /// </summary>
    /// <param name="championshipId">Id of championship</param>
    /// <param name="sessionId">Id of session</param>
    /// <returns>Session assigned to the championship track or not</returns>
    public static async Task<bool> IsSessionInChampionshipActiveAsync(long championshipId, long sessionId)
    {
        var sessionIsActive = false;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            var sessionData = sessionQuery == null
                                  ? null
                                  : await sessionQuery.Where(s => s.Id == sessionId)
                                                      .Select(s => new SessionBaseData
                                                                   {
                                                                       SessionId = s.Id,
                                                                       SessionType = s.SessionType,
                                                                       GameVersionId = s.GameVersionId,
                                                                       TrackId = s.TrackId,
                                                                       FormulaType = s.FormulaType
                                                                   })
                                                      .FirstOrDefaultAsync()
                                                      .ConfigureAwait(false);

            if (sessionData != null)
            {
                var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

                var track = championshipTrackQuery == null
                                ? null
                                : await championshipTrackQuery.Where(t => t.ChampionshipId == championshipId
                                                                          && t.TrackId == sessionData.TrackId)
                                                              .Select(t => new
                                                                           {
                                                                               t.QualifyingSessionId,
                                                                               t.SprintQualifyingSessionId,
                                                                               t.RaceSessionId,
                                                                               t.SprintSessionId
                                                                           })
                                                              .FirstOrDefaultAsync()
                                                              .ConfigureAwait(false);

                await AdjustSessionTypeAsync(sessionData, dbFactory).ConfigureAwait(false);

                if (track != null)
                {
                    sessionIsActive = sessionData.SessionType switch
                                      {
                                          SessionType.OneShotQualifying or SessionType.ShortQualifying or SessionType.Qualifying3 => track.QualifyingSessionId == sessionId,
                                          SessionType.OneShotSprintShootout or SessionType.ShortSprintShootout or SessionType.SprintShootout3 => track.SprintQualifyingSessionId == sessionId,
                                          SessionType.Race or SessionType.Race2 => track.RaceSessionId == sessionId,
                                          SessionType.Sprint => track.SprintSessionId == sessionId,
                                          _ => false
                                      };
                }
            }
        }

        return sessionIsActive;
    }

    /// <summary>
    /// Adds a finished session to the track of the running championship of its game version
    /// </summary>
    /// <param name="sessionId">Id of the session that is added to the championship</param>
    /// <returns>Result of the assignment</returns>
    public static async Task<ChampionshipSessionResult> AddSessionToChampionshipAsync(long sessionId)
    {
        if (sessionId <= 0)
        {
            return ChampionshipSessionResult.InvalidSession;
        }

        var result = ChampionshipSessionResult.SessionNotFound;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            var sessionData = sessionQuery == null
                                  ? null
                                  : await sessionQuery.Select(s => new SessionBaseData
                                                                   {
                                                                       SessionId = s.Id,
                                                                       SessionType = s.SessionType,
                                                                       TrackId = s.TrackId,
                                                                       GameVersionId = s.GameVersionId,
                                                                       FormulaType = s.FormulaType
                                                                   })
                                                      .FirstOrDefaultAsync(s => s.SessionId == sessionId)
                                                      .ConfigureAwait(false);

            if (sessionData != null)
            {
                result = await AssignSessionAsync(dbFactory, sessionData).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// Creates a new championship with the given tracks. The season number is derived from the championships already
    /// stored for the same mode and game version
    /// </summary>
    /// <param name="championshipCreateData">Data to create a new championship</param>
    /// <returns>Result of the creation</returns>
    public async Task<ChampionshipCreateResult> CreateChampionshipAsync(ChampionshipCreateData? championshipCreateData)
    {
        if (IsCreateDataValid(championshipCreateData) == false)
        {
            return ChampionshipCreateResult.InvalidData;
        }

        ChampionshipCreateResult result;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var gameVersionQuery = dbFactory.GetRepository<GameVersionRepository>()?.GetQuery();

            var gameVersionExists = gameVersionQuery != null
                                    && await gameVersionQuery.AnyAsync(g => g.Id == championshipCreateData!.GameVersionId)
                                                             .ConfigureAwait(false);

            var trackIds = gameVersionExists
                               ? await LoadTrackIdsAsync(dbFactory, championshipCreateData!.Tracks!, _logger).ConfigureAwait(false)
                               : null;

            if (trackIds == null)
            {
                result = ChampionshipCreateResult.InvalidData;
            }
            else
            {
                var isCreated = await dbFactory.ExecuteInTransactionAsync(() => CreateChampionshipWithTracksAsync(dbFactory, championshipCreateData!, trackIds))
                                               .ConfigureAwait(false);

                result = isCreated ? ChampionshipCreateResult.Created : ChampionshipCreateResult.NotCreated;
            }
        }

        return result;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Checks the request to create a championship before any database access
    /// </summary>
    /// <param name="data">Data to create a new championship</param>
    /// <returns>Request is usable or not</returns>
    private static bool IsCreateDataValid(ChampionshipCreateData? data)
    {
        return data?.Tracks is not null
               && data.GameVersionId > 0
               && Enum.IsDefined((ChampionshipMode)data.Mode)
               && data.Tracks.Count >= MinimumTrackCount
               && data.Tracks.Count <= MaximumTrackCount
               && data.Tracks.Distinct()
                             .Count() == data.Tracks.Count;
    }

    /// <summary>
    /// Assigns a stored session to the running championship of its game version
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="sessionData">The stored session</param>
    /// <returns>Result of the assignment</returns>
    private static async Task<ChampionshipSessionResult> AssignSessionAsync(RepositoryFactory dbFactory, SessionBaseData sessionData)
    {
        if (IsSessionEligible(sessionData) == false)
        {
            return ChampionshipSessionResult.SessionNotEligible;
        }

        var championship = await FindRunningChampionshipAsync(dbFactory, sessionData.GameVersionId).ConfigureAwait(false);

        if (championship == null)
        {
            return ChampionshipSessionResult.NoRunningChampionship;
        }

        await AdjustSessionTypeAsync(sessionData, dbFactory).ConfigureAwait(false);

        return await SaveSessionToChampionshipAsync(dbFactory, sessionData, championship).ConfigureAwait(false);
    }

    /// <summary>
    /// Resolves the given track numbers to the database ids of the stored tracks
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="trackNumbers">Game track numbers in request order</param>
    /// <param name="logger">Logger for the first track number that is not known</param>
    /// <returns>Database ids of the tracks in request order, or <see langword="null"/> at the first unknown number</returns>
    private static async Task<List<long>?> LoadTrackIdsAsync(RepositoryFactory dbFactory, List<long> trackNumbers, ILogger logger)
    {
        var trackQuery = dbFactory.GetRepository<TrackRepository>()?.GetQuery(ignoreAutoIncludes: true);

        if (trackQuery == null)
        {
            return null;
        }

        var storedTracks = await trackQuery.Select(t => new
                                                        {
                                                            t.TrackNumber,
                                                            t.Id
                                                        })
                                           .ToListAsync()
                                           .ConfigureAwait(false);

        var trackIdPerNumber = new Dictionary<long, long>();

        foreach (var storedTrack in storedTracks)
        {
            trackIdPerNumber.TryAdd(storedTrack.TrackNumber, storedTrack.Id);
        }

        List<long> trackIds = [];

        foreach (var trackNumber in trackNumbers)
        {
            if (trackIdPerNumber.TryGetValue(trackNumber, out var trackId) == false)
            {
                // Only the first unknown number is logged, so a large request cannot flood the log
                logger.UnknownTrackNumber(trackNumber);

                return null;
            }

            trackIds.Add(trackId);
        }

        return trackIds;
    }

    /// <summary>
    /// Writes a new championship and its tracks; meant to run inside one transaction
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="data">Data to create a new championship</param>
    /// <param name="trackIds">Database ids of the tracks in request order</param>
    /// <returns><see langword="true"/> when the championship and all its tracks were written</returns>
    private static async Task<bool> CreateChampionshipWithTracksAsync(RepositoryFactory dbFactory, ChampionshipCreateData data, List<long> trackIds)
    {
        var championshipRepository = dbFactory.GetRepository<ChampionshipRepository>();

        if (championshipRepository == null)
        {
            return false;
        }

        var mode = (ChampionshipMode)data.Mode;
        var championships = await championshipRepository.GetQuery()
                                                        !.CountAsync(c => c.Mode == mode
                                                                          && c.GameVersionId == data.GameVersionId)
                                                        .ConfigureAwait(false);

        // The entity is created here, so a retry never adds an entity that already carries an id
        var championship = new ChampionshipEntity
                           {
                               GameVersionId = data.GameVersionId,
                               Mode = mode,
                               Number = (ushort)(championships + 1)
                           };

        // The insert fills the generated id, so the new season is used directly instead of re-reading it
        return await championshipRepository.AddAsync(championship).ConfigureAwait(false)
               && await AddTracksToChampionshipAsync(trackIds, dbFactory, championship).ConfigureAwait(false);
    }

    /// <summary>
    /// Finds the running championship of a game version: the newest one that is not marked finished
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="gameVersionId">Id of the game version</param>
    /// <returns>Running championship, or <see langword="null"/> when none runs</returns>
    private static async Task<ChampionshipEntity?> FindRunningChampionshipAsync(RepositoryFactory dbFactory, long gameVersionId)
    {
        var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();

        return championshipQuery == null
                   ? null
                   : await championshipQuery.Where(c => c.GameVersionId == gameVersionId
                                                        && c.DbIsFinished == 0)
                                            .OrderByDescending(c => c.Id)
                                            .FirstOrDefaultAsync()
                                            .ConfigureAwait(false);
    }

    /// <summary>
    /// Can the session be assigned to a championship?
    /// </summary>
    /// <param name="session">Session</param>
    /// <returns>Session has a type with a slot and was driven with F1 cars</returns>
    private static bool IsSessionEligible(SessionBaseData session)
    {
        return IsSessionTypeValid(session.SessionType)
               && session.FormulaType is Formula.F1Modern or Formula.F12026;
    }

    /// <summary>
    /// Loads the AI difficulty of every given session with a single query
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="sessionIds">Database ids of the sessions</param>
    /// <returns>AI difficulty per database id of the session</returns>
    private static async Task<Dictionary<long, int>> LoadDifficultiesAsync(RepositoryFactory dbFactory, List<long> sessionIds)
    {
        var difficulties = new Dictionary<long, int>();

        var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery(ignoreAutoIncludes: true);

        if (sessionQuery == null || sessionIds.Count == 0)
        {
            return difficulties;
        }

        var sessions = await sessionQuery.Where(s => sessionIds.Contains(s.Id))
                                         .Select(s => new
                                                      {
                                                          s.Id,
                                                          s.AiDifficulty
                                                      })
                                         .ToListAsync()
                                         .ConfigureAwait(false);

        foreach (var session in sessions)
        {
            difficulties[session.Id] = session.AiDifficulty;
        }

        return difficulties;
    }

    /// <summary>
    /// Loads the tracks of all given championships with a single query
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="dbChampionships">Championships whose tracks are loaded</param>
    /// <returns>Tracks per database id of the championship</returns>
    private static async Task<Dictionary<long, List<ChampionshipTrackEntity>>> LoadChampionshipTracksAsync(RepositoryFactory dbFactory, List<ChampionshipEntity> dbChampionships)
    {
        var championshipTracks = new Dictionary<long, List<ChampionshipTrackEntity>>();

        // Only the track and the session ids are read, so the auto-included sessions are not needed
        var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery(ignoreAutoIncludes: true);

        if (championshipTrackQuery == null)
        {
            return championshipTracks;
        }

        var championshipIds = dbChampionships.Select(c => c.Id)
                                             .ToList();

        var tracks = await championshipTrackQuery.Where(t => championshipIds.Contains(t.ChampionshipId))
                                                 .OrderBy(t => t.Id)
                                                 .ToListAsync()
                                                 .ConfigureAwait(false);

        foreach (var track in tracks)
        {
            if (championshipTracks.TryGetValue(track.ChampionshipId, out var tracksOfChampionship) == false)
            {
                tracksOfChampionship = [];

                championshipTracks[track.ChampionshipId] = tracksOfChampionship;
            }

            tracksOfChampionship.Add(track);
        }

        return championshipTracks;
    }

    /// <summary>
    /// Loads the finish position of the human controlled participant of every session referenced by the given tracks
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="sessionIds">Database ids of the sessions referenced by the tracks</param>
    /// <returns>Finish position per database id of the session</returns>
    private static async Task<Dictionary<long, int>> LoadGridPositionsAsync(RepositoryFactory dbFactory, List<long> sessionIds)
    {
        var gridPositions = new Dictionary<long, int>();

        if (sessionIds.Count == 0)
        {
            return gridPositions;
        }

        var participantQuery = dbFactory.GetRepository<ParticipantRepository>()?.GetQuery(ignoreAutoIncludes: true);
        var finalQuery = dbFactory.GetRepository<FinalClassificationRepository>()?.GetQuery();

        if (participantQuery == null || finalQuery == null)
        {
            return gridPositions;
        }

        var humanParticipants = await participantQuery.Where(p => sessionIds.Contains(p.SessionId)
                                                                  && p.DbIsHumanControlled == 1)
                                                      .OrderBy(p => p.Id)
                                                      .Select(p => new
                                                                   {
                                                                       p.SessionId,
                                                                       p.Id
                                                                   })
                                                      .ToListAsync()
                                                      .ConfigureAwait(false);

        var humanParticipantPerSession = new Dictionary<long, long>();

        foreach (var humanParticipant in humanParticipants)
        {
            humanParticipantPerSession.TryAdd(humanParticipant.SessionId, humanParticipant.Id);
        }

        if (humanParticipantPerSession.Count == 0)
        {
            return gridPositions;
        }

        var humanParticipantIds = humanParticipantPerSession.Values.ToList();

        var finishPositions = await finalQuery.Where(f => sessionIds.Contains(f.SessionId)
                                                          && humanParticipantIds.Contains(f.ParticipantId))
                                              .Select(f => new
                                                           {
                                                               f.SessionId,
                                                               f.ParticipantId,
                                                               f.FinishPosition
                                                           })
                                              .ToListAsync()
                                              .ConfigureAwait(false);

        foreach (var finishPosition in finishPositions)
        {
            if (humanParticipantPerSession.TryGetValue(finishPosition.SessionId, out var participantId)
                && participantId == finishPosition.ParticipantId)
            {
                gridPositions.TryAdd(finishPosition.SessionId, finishPosition.FinishPosition);
            }
        }

        return gridPositions;
    }

    /// <summary>
    /// Collects the database ids of all sessions referenced by the given championship tracks
    /// </summary>
    /// <param name="championshipTracks">Tracks per database id of the championship</param>
    /// <returns>Database ids of the referenced sessions</returns>
    private static List<long> CollectSessionIds(Dictionary<long, List<ChampionshipTrackEntity>> championshipTracks)
    {
        var sessionIds = new HashSet<long>();

        foreach (var track in championshipTracks.Values.SelectMany(tracks => tracks))
        {
            AddSessionId(sessionIds, track.QualifyingSessionId);
            AddSessionId(sessionIds, track.SprintQualifyingSessionId);
            AddSessionId(sessionIds, track.SprintSessionId);
            AddSessionId(sessionIds, track.RaceSessionId);
        }

        return [.. sessionIds];
    }

    /// <summary>
    /// Adds the database id of a session to the given set when it references an existing session
    /// </summary>
    /// <param name="sessionIds">Set the database id is added to</param>
    /// <param name="sessionId">Database id of the session</param>
    private static void AddSessionId(HashSet<long> sessionIds, long? sessionId)
    {
        if (sessionId > 0)
        {
            sessionIds.Add(sessionId.Value);
        }
    }

    /// <summary>
    /// Fills the tracks of a championship from the already loaded tracks and grid positions
    /// </summary>
    /// <param name="championshipData">Championship data</param>
    /// <param name="championshipTracks">Tracks per database id of the championship</param>
    /// <param name="gridPositions">Finish position per database id of the session</param>
    /// <param name="difficulties">AI difficulty per database id of the session</param>
    private static void LoadTracks(ChampionshipViewData championshipData,
                                   Dictionary<long, List<ChampionshipTrackEntity>> championshipTracks,
                                   Dictionary<long, int> gridPositions,
                                   Dictionary<long, int> difficulties)
    {
        if (championshipTracks.TryGetValue(championshipData.ChampionshipId, out var tracks) == false
            || tracks.Count == 0)
        {
            return;
        }

        foreach (var track in tracks)
        {
            var trackData = new ChampionshipTrackViewData
                            {
                                ChampionshipTrackId = track.TrackId,
                                QualifyingPosition = GetGridPosition(gridPositions, track.QualifyingSessionId),
                                SprintQualifyingPosition = GetGridPosition(gridPositions, track.SprintQualifyingSessionId),
                                SprintPosition = GetGridPosition(gridPositions, track.SprintSessionId),
                                RacePosition = GetGridPosition(gridPositions, track.RaceSessionId),
                                QualifyingDifficulty = GetDifficulty(difficulties, track.QualifyingSessionId),
                                SprintQualifyingDifficulty = GetDifficulty(difficulties, track.SprintQualifyingSessionId),
                                SprintDifficulty = GetDifficulty(difficulties, track.SprintSessionId),
                                RaceDifficulty = GetDifficulty(difficulties, track.RaceSessionId)
                            };

            CalculatePoints(trackData);

            championshipData.Tracks.Add(trackData);
        }
    }

    /// <summary>
    /// Add tracks to championship
    /// </summary>
    /// <param name="trackIds">Database ids of the tracks in request order</param>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="championship">Championship</param>
    /// <returns><see langword="true"/> when every track was added</returns>
    private static async Task<bool> AddTracksToChampionshipAsync(List<long> trackIds, RepositoryFactory dbFactory, ChampionshipEntity championship)
    {
        var championshipTrackRepository = dbFactory.GetRepository<ChampionshipTrackRepository>();

        if (championshipTrackRepository == null)
        {
            return false;
        }

        foreach (var trackId in trackIds)
        {
            var isAdded = await championshipTrackRepository.AddAsync(new ChampionshipTrackEntity
                                                                     {
                                                                         ChampionshipId = championship.Id,
                                                                         TrackId = trackId
                                                                     })
                                                           .ConfigureAwait(false);

            if (isAdded == false)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Is session type a valid for championship?
    /// </summary>
    /// <param name="sessionType">Session type</param>
    /// <returns>Valid or not</returns>
    private static bool IsSessionTypeValid(SessionType sessionType)
    {
        var isValid = sessionType switch
                      {
                          SessionType.OneShotQualifying => true,
                          SessionType.ShortQualifying => true,
                          SessionType.Qualifying3 => true,
                          SessionType.OneShotSprintShootout => true,
                          SessionType.ShortSprintShootout => true,
                          SessionType.SprintShootout3 => true,
                          SessionType.Race => true,
                          SessionType.Race2 => true,
                          SessionType.Sprint => true,
                          _ => false
                      };

        return isValid;
    }

    /// <summary>
    /// Saves the session data to the specified championship, associating it with the appropriate track
    /// </summary>
    /// <param name="dbFactory">The factory used to retrieve repositories for database operations</param>
    /// <param name="sessionData">The session data to be saved, including track and session details</param>
    /// <param name="championship">The championship entity to which the session data will be added</param>
    /// <returns>Result of the assignment</returns>
    private static async Task<ChampionshipSessionResult> SaveSessionToChampionshipAsync(RepositoryFactory dbFactory, SessionBaseData sessionData, ChampionshipEntity championship)
    {
        var result = ChampionshipSessionResult.TrackNotInChampionship;

        var championshipTrackRepository = dbFactory.GetRepository<ChampionshipTrackRepository>();
        var championshipTrackQuery = championshipTrackRepository?.GetQuery();

        var championshipTrack = championshipTrackQuery == null
                                    ? null
                                    : await championshipTrackQuery.FirstOrDefaultAsync(t => t.TrackId == sessionData.TrackId
                                                                                            && t.ChampionshipId == championship.Id)
                                                                  .ConfigureAwait(false);

        if (championshipTrack != null)
        {
            await MoveSprintRaceAsync(dbFactory, sessionData, championshipTrack).ConfigureAwait(false);

            if (SetChampionShipSession(sessionData, championshipTrack))
            {
                var isRefreshed = championshipTrackRepository != null
                                  && await championshipTrackRepository.RefreshAsync(ct => ct.Id == championshipTrack.Id,
                                                                                    obj =>
                                                                                    {
                                                                                        obj.QualifyingSessionId = championshipTrack.QualifyingSessionId;
                                                                                        obj.SprintQualifyingSessionId = championshipTrack.SprintQualifyingSessionId;
                                                                                        obj.RaceSessionId = championshipTrack.RaceSessionId;
                                                                                        obj.SprintSessionId = championshipTrack.SprintSessionId;
                                                                                    })
                                                                      .ConfigureAwait(false);

                result = isRefreshed ? ChampionshipSessionResult.Added : ChampionshipSessionResult.NotAdded;
            }
        }

        return result;
    }

    /// <summary>
    /// Adjusts the session type of a race to sprint when the sprint rule of the session endpoints labels it so
    /// </summary>
    /// <param name="session">The session data to be adjusted. This parameter cannot be null</param>
    /// <param name="dbFactory">The repository factory used to query session data. This parameter cannot be null</param>
    /// <returns>Task</returns>
    private static async Task AdjustSessionTypeAsync(SessionBaseData session, RepositoryFactory dbFactory)
    {
        if (session.SessionType is SessionType.Race)
        {
            var isSprint = await IsSprintRaceAsync(dbFactory, session.SessionId, session.TrackId, session.GameVersionId).ConfigureAwait(false);

            if (isSprint)
            {
                session.SessionType = SessionType.Sprint;
            }
        }
    }

    /// <summary>
    /// Decides with the shared sprint rule whether a race is a sprint race
    /// </summary>
    /// <param name="dbFactory">The repository factory used to query session data</param>
    /// <param name="sessionId">Database id of the race</param>
    /// <param name="trackId">Database id of the track of the race</param>
    /// <param name="gameVersionId">Database id of the game version of the race</param>
    /// <returns>The race is a sprint race or not</returns>
    private static async Task<bool> IsSprintRaceAsync(RepositoryFactory dbFactory, long sessionId, long trackId, long gameVersionId)
    {
        var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();
        var attrQuery = dbFactory.GetRepository<SessionAttributesRepository>()?.GetQuery();

        if (sessionQuery == null || attrQuery == null)
        {
            return false;
        }

        var race = new SessionViewData
                   {
                       SessionDbId = sessionId,
                       SessionType = SessionType.Race,
                       TrackId = trackId,
                       GameVersionId = gameVersionId
                   };

        var finishedSessions = await SessionService.LoadFinishedSessionsOfTrackAsync(sessionQuery, attrQuery, race).ConfigureAwait(false);

        SprintRaceDetector.MarkSprintRaces([race], finishedSessions);

        return race.SessionType == SessionType.Sprint;
    }

    /// <summary>
    /// Moves the race of the race slot to the sprint slot when the session being assigned is the race 2 that makes the
    /// race a sprint race
    /// </summary>
    /// <param name="dbFactory">The repository factory used to query session data</param>
    /// <param name="session">The session that is assigned</param>
    /// <param name="championshipTrack">The championship track whose slots are updated</param>
    /// <returns>Task</returns>
    private static async Task MoveSprintRaceAsync(RepositoryFactory dbFactory, SessionBaseData session, ChampionshipTrackEntity championshipTrack)
    {
        var raceSessionId = championshipTrack.RaceSessionId;

        if (session.SessionType != SessionType.Race2 || raceSessionId is null or <= 0 || raceSessionId == session.SessionId)
        {
            return;
        }

        var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

        var isRace = sessionQuery != null
                     && await sessionQuery.AnyAsync(s => s.Id == raceSessionId.Value
                                                         && s.SessionType == SessionType.Race)
                                          .ConfigureAwait(false);

        if (isRace && await IsSprintRaceAsync(dbFactory, raceSessionId.Value, session.TrackId, session.GameVersionId).ConfigureAwait(false))
        {
            championshipTrack.SprintSessionId = raceSessionId;
        }
    }

    /// <summary>
    /// Associates a session with the appropriate championship track session type
    /// </summary>
    /// <param name="session">The session to be set, containing details such as its type and identifier</param>
    /// <param name="championshipTrack">The championship track entity to update with the session information</param>
    /// <returns>
    /// <see langword="true"/> if the session was successfully associated with the championship track; otherwise, <see
    /// langword="false"/> if the session type is unsupported
    /// </returns>
    private static bool SetChampionShipSession(SessionBaseData session, ChampionshipTrackEntity championshipTrack)
    {
        var isSessionSet = true;

        switch (session.SessionType)
        {
            case SessionType.OneShotQualifying:
            case SessionType.ShortQualifying:
            case SessionType.Qualifying3:
                {
                    championshipTrack.QualifyingSessionId = session.SessionId;
                }
                break;

            case SessionType.OneShotSprintShootout:
            case SessionType.ShortSprintShootout:
            case SessionType.SprintShootout3:
                {
                    championshipTrack.SprintQualifyingSessionId = session.SessionId;
                }
                break;

            case SessionType.Sprint:
                {
                    championshipTrack.SprintSessionId = session.SessionId;

                    // The same session must not score as race and as sprint
                    if (championshipTrack.RaceSessionId == session.SessionId)
                    {
                        championshipTrack.RaceSessionId = null;
                    }
                }
                break;

            case SessionType.Race:
            case SessionType.Race2:
                {
                    championshipTrack.RaceSessionId = session.SessionId;

                    // The same session must not score as race and as sprint
                    if (championshipTrack.SprintSessionId == session.SessionId)
                    {
                        championshipTrack.SprintSessionId = null;
                    }
                }
                break;

            default:
                {
                    isSessionSet = false;
                }
                break;
        }

        return isSessionSet;
    }

    /// <summary>
    /// Retrieves the grid position of a human-controlled participant in a specified session
    /// </summary>
    /// <param name="gridPositions">Finish position per database id of the session</param>
    /// <param name="sessionId">
    /// The identifier of the session for which the grid position is being retrieved. Must be greater than 0 to perform
    /// the lookup; otherwise, the method returns 0
    /// </param>
    /// <returns>
    /// The grid position of the human-controlled participant in the specified session. Returns 0 if no human-controlled
    /// participant is found or if <paramref name="sessionId"/> is null or less than 1
    /// </returns>
    private static int GetGridPosition(Dictionary<long, int> gridPositions, long? sessionId)
    {
        return sessionId > 0 && gridPositions.TryGetValue(sessionId.Value, out var gridPosition)
                   ? gridPosition
                   : 0;
    }

    /// <summary>
    /// Retrieves the stored AI difficulty of the session in a slot
    /// </summary>
    /// <param name="difficulties">AI difficulty per database id of the session</param>
    /// <param name="sessionId">Database id of the session in the slot</param>
    /// <returns>AI difficulty of the session, or 0 for an empty slot</returns>
    private static int GetDifficulty(Dictionary<long, int> difficulties, long? sessionId)
    {
        return sessionId > 0 && difficulties.TryGetValue(sessionId.Value, out var difficulty)
                   ? difficulty
                   : 0;
    }

    /// <summary>
    /// Calculates and assigns race and sprint points based on the positions achieved in a championship track
    /// </summary>
    /// <param name="trackData">
    /// The track data containing race and sprint positions. The <see cref="ChampionshipTrackViewData.RacePoints"/> and
    /// <see cref="ChampionshipTrackViewData.SprintPoints"/> properties will be updated based on the positions
    /// </param>
    private static void CalculatePoints(ChampionshipTrackViewData trackData)
    {
        trackData.RacePoints = trackData.RacePosition switch
                               {
                                   1 => 25,
                                   2 => 18,
                                   3 => 15,
                                   4 => 12,
                                   5 => 10,
                                   6 => 8,
                                   7 => 6,
                                   8 => 4,
                                   9 => 2,
                                   10 => 1,
                                   _ => 0
                               };

        trackData.SprintPoints = trackData.SprintPosition switch
                                 {
                                     1 => 8,
                                     2 => 7,
                                     3 => 6,
                                     4 => 5,
                                     5 => 4,
                                     6 => 3,
                                     7 => 2,
                                     8 => 1,
                                     _ => 0
                                 };
    }

    #endregion // Private methods
}