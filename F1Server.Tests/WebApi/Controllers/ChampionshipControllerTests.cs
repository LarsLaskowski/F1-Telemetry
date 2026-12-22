using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Championships;
using F1Server.WebApi.Controllers;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Contains unit tests verifying that the asynchronous actions of the <see cref="ChampionshipController"/> read and
/// write the expected championship data
/// </summary>
[TestClass]
public class ChampionshipControllerTests
{
    #region Constants

    /// <summary>
    /// Number of tracks a new championship is created with
    /// </summary>
    private const int ChampionshipTrackCount = 6;

    /// <summary>
    /// Text of the answer to championship data that cannot be used
    /// </summary>
    private const string InvalidChampionshipDataMessage = "Invalid championship data. GameVersionId must name a stored game version, mode must be 0, 1 or 2, and tracks must hold 6 to 64 different known track numbers.";

    /// <summary>
    /// Text of the answer to a session that cannot be part of a championship
    /// </summary>
    private const string SessionNotEligibleMessage = "Only qualifying, sprint shootout, sprint and race sessions of F1 cars can be added to a championship!";

    /// <summary>
    /// Text of the answer to a session of a game version without a running championship
    /// </summary>
    private const string NoRunningChampionshipMessage = "No running championship for the game version of the session!";

    /// <summary>
    /// Text of the answer to a session of a track the running championship lacks
    /// </summary>
    private const string TrackNotInChampionshipMessage = "Track is not part of the championship!";

    /// <summary>
    /// Track number no track of the test database has
    /// </summary>
    private const long UnknownTrackNumber = 999001;

    #endregion // Constants

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates the entity graph read by the tests in this class
    /// </summary>
    /// <param name="context">Test context</param>
    /// <returns>Task</returns>
    [ClassInitialize]
    public static async Task ClassInit(TestContext context)
    {
        await ControllerTestData.EnsureCreatedAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a controller instance
    /// </summary>
    /// <returns>Controller</returns>
    private static ChampionshipController CreateController()
    {
        return new ChampionshipController(NullLogger<ChampionshipController>.Instance,
                                          new ChampionshipService(NullLogger<ChampionshipService>.Instance));
    }

    /// <summary>
    /// Reads the championship returned by the list for the given id
    /// </summary>
    /// <param name="championshipId">Database id of the championship</param>
    /// <returns>Championship</returns>
    private static async Task<ChampionshipViewData> GetChampionshipAsync(long championshipId)
    {
        var championships = await CreateController().Get().ConfigureAwait(false);

        var championship = championships.ToList()
                                        .Find(c => c.ChampionshipId == championshipId);

        Assert.IsNotNull(championship, "The created championship should be returned!");

        return championship;
    }

    /// <summary>
    /// Adds a championship with a track of the test data, plus a finished race and a finished race 2 of a new game version
    /// </summary>
    /// <param name="gameVersion">Version of the new game version</param>
    /// <param name="race">Database id of the race</param>
    /// <param name="race2">Database id of the race 2</param>
    /// <returns>Database id of the championship</returns>
    private static long AddRaceWeekend(int gameVersion, out long race, out long race2)
    {
        var gameVersionId = ControllerTestData.AddGameVersion(gameVersion);

        race = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);
        race2 = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        return ControllerTestData.AddChampionship(gameVersionId);
    }

    /// <summary>
    /// Adds a championship with a given database id
    /// </summary>
    /// <param name="championshipId">Database id of the championship</param>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <param name="number">Season number</param>
    private static void AddChampionshipWithId(long championshipId, long gameVersionId, ushort number)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipEntity = new ChampionshipEntity
                                     {
                                         Id = championshipId,
                                         GameVersionId = gameVersionId,
                                         Mode = ChampionshipMode.Career,
                                         Number = number
                                     };

            Assert.IsTrue(dbFactory.GetRepository<ChampionshipRepository>()?.Add(championshipEntity), "Championship entity could not be added to the database!");
        }
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a created championship is returned with the tracks and the points of its human driver
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerGetReturnsChampionshipWithTracks()
    {
        var championshipId = ControllerTestData.AddChampionship(ControllerTestData.GameVersionId, ControllerTestData.SessionId);

        var controller = CreateController();

        var championships = await controller.Get().ConfigureAwait(false);

        var championship = championships.ToList()
                                        .Find(c => c.ChampionshipId == championshipId);

        Assert.IsNotNull(championship, "The created championship should be returned!");
        Assert.AreEqual(ControllerTestData.GameVersionName, championship.GameVersionName, "The game version name of the championship should be returned!");
        Assert.IsNotNull(championship.Tracks, "The tracks of the championship should be returned!");
        Assert.HasCount(1, championship.Tracks, "The single track of the championship should be returned!");

        // The human driver finished the qualifying session first, so the grid position is read from its final classification
        Assert.AreEqual(ControllerTestData.HumanFinishPosition,
                        championship.Tracks[0].QualifyingPosition,
                        "The finish position of the human driver of the qualifying session should be returned!");
    }

    /// <summary>
    /// Verifies that the grid positions are resolved per championship when several championships are returned at once
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerGetResolvesGridPositionsOfEveryChampionship()
    {
        const int firstFinishPosition = 2;
        const int secondFinishPosition = 5;

        var firstSessionId = ControllerTestData.AddSessionWithFinalClassification(firstFinishPosition);
        var secondSessionId = ControllerTestData.AddSessionWithFinalClassification(secondFinishPosition);

        var firstChampionshipId = ControllerTestData.AddChampionship(ControllerTestData.AddGameVersion(3793), firstSessionId);
        var secondChampionshipId = ControllerTestData.AddChampionship(ControllerTestData.AddGameVersion(3794), secondSessionId);

        var controller = CreateController();

        var championships = (await controller.Get().ConfigureAwait(false)).ToList();

        var firstChampionship = championships.Find(c => c.ChampionshipId == firstChampionshipId);
        var secondChampionship = championships.Find(c => c.ChampionshipId == secondChampionshipId);

        Assert.IsNotNull(firstChampionship, "The first created championship should be returned!");
        Assert.IsNotNull(secondChampionship, "The second created championship should be returned!");
        Assert.IsNotNull(firstChampionship.Tracks, "The tracks of the first championship should be returned!");
        Assert.IsNotNull(secondChampionship.Tracks, "The tracks of the second championship should be returned!");
        Assert.HasCount(1, firstChampionship.Tracks, "The single track of the first championship should be returned!");
        Assert.HasCount(1, secondChampionship.Tracks, "The single track of the second championship should be returned!");

        // The qualifying session is reported as qualifying position, so every championship keeps the finish
        // position of the human driver of its own session
        Assert.AreEqual(firstFinishPosition,
                        firstChampionship.Tracks[0].QualifyingPosition,
                        "The first championship should report the finish position of its own qualifying session!");

        Assert.AreEqual(secondFinishPosition,
                        secondChampionship.Tracks[0].QualifyingPosition,
                        "The second championship should report the finish position of its own qualifying session!");
    }

    /// <summary>
    /// Verifies that a championship without assigned sessions reports no grid positions
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerGetReturnsZeroGridPositionsWithoutAssignedSessions()
    {
        var championshipId = ControllerTestData.AddChampionship(ControllerTestData.AddGameVersion(3795));

        var controller = CreateController();

        var championships = await controller.Get().ConfigureAwait(false);

        var championship = championships.ToList()
                                        .Find(c => c.ChampionshipId == championshipId);

        Assert.IsNotNull(championship, "The created championship should be returned!");
        Assert.IsNotNull(championship.Tracks, "The tracks of the championship should be returned!");

        var trackData = championship.Tracks[0];

        Assert.AreEqual(0, trackData.QualifyingPosition, "Without an assigned session the qualifying position should be zero!");
        Assert.AreEqual(0, trackData.SprintQualifyingPosition, "Without an assigned session the sprint qualifying position should be zero!");
        Assert.AreEqual(0, trackData.SprintPosition, "Without an assigned session the sprint position should be zero!");
        Assert.AreEqual(0, trackData.RacePosition, "Without an assigned session the race position should be zero!");
    }

    /// <summary>
    /// Verifies that a championship is created with the requested tracks
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerCreateChampionshipStoresChampionshipWithTracks()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3781);

        var trackNumbers = ControllerTestData.AddTracks(ChampionshipTrackCount);

        var controller = CreateController();

        var result = await controller.CreateChampionship(new ChampionshipCreateData
                                                         {
                                                             GameVersionId = gameVersionId,
                                                             Mode = (int)ChampionshipMode.Career,
                                                             Tracks = trackNumbers
                                                         })
                                     .ConfigureAwait(false);

        Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Creating the championship should report success!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();

            Assert.IsNotNull(championshipQuery, "Championship query should be resolvable!");

            var championship = await championshipQuery.FirstOrDefaultAsync(c => c.GameVersionId == gameVersionId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsNotNull(championship, "The created championship should be stored!");
            Assert.AreEqual(1, championship.Number, "The first championship of a game version should be season one!");

            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var trackCount = await championshipTrackQuery.CountAsync(t => t.ChampionshipId == championship.Id, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.AreEqual(ChampionshipTrackCount, trackCount, "Every requested track should be added to the championship!");
        }
    }

    /// <summary>
    /// Verifies that a second season of the same mode and game version gets its own tracks instead of extending the
    /// tracks of the first season
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerCreateChampionshipStoresTracksOfSecondSeason()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3788);

        var firstSeasonTracks = ControllerTestData.AddTracks(ChampionshipTrackCount);
        var secondSeasonTracks = ControllerTestData.AddTracks(ChampionshipTrackCount);

        var controller = CreateController();

        var firstResult = await controller.CreateChampionship(new ChampionshipCreateData
                                                              {
                                                                  GameVersionId = gameVersionId,
                                                                  Mode = (int)ChampionshipMode.Career,
                                                                  Tracks = firstSeasonTracks
                                                              })
                                          .ConfigureAwait(false);

        Assert.IsTrue((firstResult as OkObjectResult)?.Value as bool?, "Creating the first season should report success!");

        var secondResult = await controller.CreateChampionship(new ChampionshipCreateData
                                                               {
                                                                   GameVersionId = gameVersionId,
                                                                   Mode = (int)ChampionshipMode.Career,
                                                                   Tracks = secondSeasonTracks
                                                               })
                                           .ConfigureAwait(false);

        Assert.IsTrue((secondResult as OkObjectResult)?.Value as bool?, "Creating the second season should report success!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();

            Assert.IsNotNull(championshipQuery, "Championship query should be resolvable!");

            var championships = await championshipQuery.Where(c => c.GameVersionId == gameVersionId)
                                                       .OrderBy(c => c.Number)
                                                       .ToListAsync(TestContext.CancellationToken)
                                                       .ConfigureAwait(false);

            Assert.HasCount(2, championships, "Both seasons of the game version should be stored!");
            Assert.AreEqual(2, championships[1].Number, "The second championship of a game version should be season two!");

            var trackQuery = dbFactory.GetRepository<TrackRepository>()?.GetQuery();

            Assert.IsNotNull(trackQuery, "Track query should be resolvable!");

            // Both sides are ordered by the track id, so the sequences stay comparable regardless of the order the
            // database returns the rows in
            var expectedFirstSeasonTrackIds = await trackQuery.Where(t => firstSeasonTracks.Contains(t.TrackNumber))
                                                              .OrderBy(t => t.Id)
                                                              .Select(t => t.Id)
                                                              .ToListAsync(TestContext.CancellationToken)
                                                              .ConfigureAwait(false);

            var expectedSecondSeasonTrackIds = await trackQuery.Where(t => secondSeasonTracks.Contains(t.TrackNumber))
                                                               .OrderBy(t => t.Id)
                                                               .Select(t => t.Id)
                                                               .ToListAsync(TestContext.CancellationToken)
                                                               .ConfigureAwait(false);

            Assert.HasCount(ChampionshipTrackCount, expectedFirstSeasonTrackIds, "Every requested track of the first season should be stored!");
            Assert.HasCount(ChampionshipTrackCount, expectedSecondSeasonTrackIds, "Every requested track of the second season should be stored!");

            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var firstSeasonTrackIds = await championshipTrackQuery.Where(t => t.ChampionshipId == championships[0].Id)
                                                                  .OrderBy(t => t.TrackId)
                                                                  .Select(t => t.TrackId)
                                                                  .ToListAsync(TestContext.CancellationToken)
                                                                  .ConfigureAwait(false);

            var secondSeasonTrackIds = await championshipTrackQuery.Where(t => t.ChampionshipId == championships[1].Id)
                                                                   .OrderBy(t => t.TrackId)
                                                                   .Select(t => t.TrackId)
                                                                   .ToListAsync(TestContext.CancellationToken)
                                                                   .ConfigureAwait(false);

            Assert.AreSequenceEqual(expectedFirstSeasonTrackIds,
                                    firstSeasonTrackIds,
                                    "The first season should keep exactly the tracks it was created with!");

            Assert.AreSequenceEqual(expectedSecondSeasonTrackIds,
                                    secondSeasonTrackIds,
                                    "The second season should carry exactly the tracks it was created with!");
        }
    }

    /// <summary>
    /// Verifies that championship data without enough tracks is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerCreateChampionshipWithTooFewTracksReturnsBadRequest()
    {
        var controller = CreateController();

        var result = await controller.CreateChampionship(new ChampionshipCreateData
                                                         {
                                                             GameVersionId = ControllerTestData.GameVersionId,
                                                             Mode = (int)ChampionshipMode.Career,
                                                             Tracks = [1, 2, 3]
                                                         })
                                     .ConfigureAwait(false);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result, "A championship with less than six tracks should be rejected!");
    }

    /// <summary>
    /// Verifies that the id of the running championship of the session is returned
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerIsActiveChampionshipReturnsChampionshipId()
    {
        // A dedicated game version keeps the championship of this test the only one of its game version
        var gameVersionId = ControllerTestData.AddGameVersion(3782);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var controller = CreateController();

        var activeChampionship = await controller.IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(championshipId, activeChampionship, "The running championship of the game version of the session should be reported!");
    }

    /// <summary>
    /// Verifies that a session type that cannot be part of a championship is not reported as active
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerIsActiveChampionshipForUnsupportedSessionTypeReturnsZero()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3783);

        var sessionId = ControllerTestData.AddSession(SessionType.Practice1, isFinished: true, gameVersionId);

        ControllerTestData.AddChampionship(gameVersionId);

        var controller = CreateController();

        var activeChampionship = await controller.IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(0L, activeChampionship, "A practice session must not be reported as part of a championship!");
    }

    /// <summary>
    /// Verifies that a session already assigned to a championship track is reported as active
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerIsSessionInChampionshipActiveReturnsTrueForAssignedSession()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3784);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId, sessionId);

        var controller = CreateController();

        var isActive = await controller.IsSessionInChampionshipActive(championshipId, sessionId).ConfigureAwait(false);

        Assert.IsTrue(isActive, "A session assigned as qualifying session should be reported as active!");
    }

    /// <summary>
    /// Verifies that a session that is not assigned to the championship track is not reported as active
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerIsSessionInChampionshipActiveReturnsFalseForUnassignedSession()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3785);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var controller = CreateController();

        var isActive = await controller.IsSessionInChampionshipActive(championshipId, sessionId).ConfigureAwait(false);

        Assert.IsFalse(isActive, "A session that is not assigned to the championship track must not be reported as active!");
    }

    /// <summary>
    /// Verifies that a qualifying session is stored as qualifying session of the championship track
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerAddToChampionshipAssignsQualifyingSession()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3786);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var controller = CreateController();

        var result = await controller.AddToChampionship(sessionId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the session to the championship should succeed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var isAssigned = await championshipTrackQuery.AnyAsync(t => t.ChampionshipId == championshipId
                                                                        && t.QualifyingSessionId == sessionId,
                                                                   TestContext.CancellationToken)
                                                         .ConfigureAwait(false);

            Assert.IsTrue(isAssigned, "The session should be stored as qualifying session of the championship track!");
        }
    }

    /// <summary>
    /// Verifies that a race preceded by a sprint shootout is stored as sprint session of the championship track
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerAddToChampionshipAssignsSprintSession()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3787);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var controller = CreateController();

        var result = await controller.AddToChampionship(raceSessionId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the sprint race to the championship should succeed!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var championshipTrack = await championshipTrackQuery.FirstOrDefaultAsync(t => t.ChampionshipId == championshipId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsNotNull(championshipTrack, "The championship track should be stored!");
            Assert.AreEqual(raceSessionId, championshipTrack.SprintSessionId, "A race preceded by a sprint shootout should be stored as sprint session!");
            Assert.IsNull(championshipTrack.RaceSessionId, "A sprint race must not be stored as race session!");
        }
    }

    /// <summary>
    /// Verifies that the race of a weekend after a sprint weekend is stored as race, and that the sprint race of the
    /// earlier weekend stays in the sprint slot
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC4")]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerAddToChampionshipAssignsRaceOfLaterWeekendAsRace()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3824);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var sprintRaceId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var race2Id = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);
        var laterRaceId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, null, null, sprintRaceId, race2Id);

        var result = await CreateController().AddToChampionship(laterRaceId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the race of the later weekend should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(laterRaceId, championshipTrack.RaceSessionId, "The race of the later weekend should be stored as race!");
        Assert.AreEqual(sprintRaceId, championshipTrack.SprintSessionId, "The sprint slot should keep the sprint race of the earlier weekend!");
    }

    /// <summary>
    /// Verifies that assigning a race to the race slot empties the sprint slot that holds the same session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerAddToChampionshipEmptiesSprintSlotOfReassignedRace()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3825);

        var raceId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, null, null, raceId, null);

        var result = await CreateController().AddToChampionship(raceId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the race again should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(raceId, championshipTrack.RaceSessionId, "The race should take the race slot!");
        Assert.IsNull(championshipTrack.SprintSessionId, "The race must not stay in the sprint slot, or it would score twice!");
    }

    /// <summary>
    /// Verifies that assigning a sprint race to the sprint slot empties the race slot that holds the same session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerAddToChampionshipEmptiesRaceSlotOfReassignedSprintRace()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3826);

        var raceId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, null, null, null, raceId);

        var result = await CreateController().AddToChampionship(raceId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the sprint race again should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(raceId, championshipTrack.SprintSessionId, "The sprint race should take the sprint slot!");
        Assert.IsNull(championshipTrack.RaceSessionId, "The sprint race must not stay in the race slot, or it would score twice!");
    }

    /// <summary>
    /// Verifies that an invalid session id is rejected before the database is queried
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerAddToChampionshipWithInvalidSessionReturnsBadRequest()
    {
        var controller = CreateController();

        var result = await controller.AddToChampionship(0).ConfigureAwait(false);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result, "A session id of zero should be rejected!");
    }

    /// <summary>
    /// Verifies that the championship points are calculated from the finish positions
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task ChampionshipControllerGetCalculatesRacePointsOfFinishPosition()
    {
        var championshipId = ControllerTestData.AddChampionship(ControllerTestData.GameVersionId, ControllerTestData.SessionId);

        var controller = CreateController();

        var championships = await controller.Get().ConfigureAwait(false);

        var championship = championships.ToList()
                                        .Find(c => c.ChampionshipId == championshipId);

        Assert.IsNotNull(championship, "The created championship should be returned!");
        Assert.IsNotNull(championship.Tracks, "The tracks of the championship should be returned!");

        var trackData = championship.Tracks[0];

        Assert.AreEqual(0, trackData.RacePoints, "Without a race session the track should not award race points!");
        Assert.AreEqual(0, trackData.SprintPoints, "Without a sprint session the track should not award sprint points!");
    }

    /// <summary>
    /// Verifies that the mode of every championship is returned
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task ChampionshipControllerGetReturnsModeOfChampionship()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3796);

        var careerId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, ControllerTestData.TrackId);
        var myTeamId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.MyTeam, false, ControllerTestData.TrackId);
        var soloId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.SoloChampionship, false, ControllerTestData.TrackId);

        var career = await GetChampionshipAsync(careerId).ConfigureAwait(false);
        var myTeam = await GetChampionshipAsync(myTeamId).ConfigureAwait(false);
        var solo = await GetChampionshipAsync(soloId).ConfigureAwait(false);

        Assert.AreEqual(ChampionshipMode.Career, career.Mode, "The career mode should be returned!");
        Assert.AreEqual(ChampionshipMode.MyTeam, myTeam.Mode, "The my team mode should be returned!");
        Assert.AreEqual(ChampionshipMode.SoloChampionship, solo.Mode, "The solo championship mode should be returned!");
    }

    /// <summary>
    /// Verifies that championship data naming an unknown track number is rejected and nothing is stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerCreateChampionshipWithUnknownTrackReturnsBadRequest()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3812);

        List<long> trackNumbers = [.. ControllerTestData.AddTracks(ChampionshipTrackCount - 1), UnknownTrackNumber];

        var result = await CreateController().CreateChampionship(new ChampionshipCreateData
                                                                 {
                                                                     GameVersionId = gameVersionId,
                                                                     Mode = (int)ChampionshipMode.Career,
                                                                     Tracks = trackNumbers
                                                                 })
                                             .ConfigureAwait(false);

        var badRequest = Assert.IsInstanceOfType<BadRequestObjectResult>(result, "An unknown track number should be rejected!");

        Assert.AreEqual(InvalidChampionshipDataMessage, badRequest.Value, "The answer should carry the invalid data text!");
        Assert.AreEqual(0, await CountChampionshipsAsync(gameVersionId).ConfigureAwait(false), "No championship should be stored!");
    }

    /// <summary>
    /// Verifies that championship data naming no stored game version is rejected and nothing is stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerCreateChampionshipWithUnknownGameVersionReturnsBadRequest()
    {
        const long unknownGameVersionId = 987654321;

        var result = await CreateController().CreateChampionship(new ChampionshipCreateData
                                                                 {
                                                                     GameVersionId = unknownGameVersionId,
                                                                     Mode = (int)ChampionshipMode.Career,
                                                                     Tracks = ControllerTestData.AddTracks(ChampionshipTrackCount)
                                                                 })
                                             .ConfigureAwait(false);

        var badRequest = Assert.IsInstanceOfType<BadRequestObjectResult>(result, "An unknown game version should be rejected!");

        Assert.AreEqual(InvalidChampionshipDataMessage, badRequest.Value, "The answer should carry the invalid data text!");
        Assert.AreEqual(0, await CountChampionshipsAsync(unknownGameVersionId).ConfigureAwait(false), "No championship should be stored!");
    }

    /// <summary>
    /// Verifies that a request without a track list is answered with the invalid data text and nothing is stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task ChampionshipControllerCreateChampionshipWithoutTracksReturnsBadRequest()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3819);

        var result = await CreateController().CreateChampionship(new ChampionshipCreateData
                                                                 {
                                                                     GameVersionId = gameVersionId,
                                                                     Mode = (int)ChampionshipMode.Career,
                                                                     Tracks = null
                                                                 })
                                             .ConfigureAwait(false);

        var badRequest = Assert.IsInstanceOfType<BadRequestObjectResult>(result, "A request without tracks should be rejected!");

        Assert.AreEqual(InvalidChampionshipDataMessage, badRequest.Value, "The answer should carry the invalid data text!");
        Assert.AreEqual(0, await CountChampionshipsAsync(gameVersionId).ConfigureAwait(false), "No championship should be stored!");
    }

    /// <summary>
    /// Verifies that a championship without tracks is returned with an empty track list
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC7")]
    public async Task ChampionshipControllerGetReturnsEmptyTracksWithoutTracks()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3798);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        var championship = await GetChampionshipAsync(championshipId).ConfigureAwait(false);

        Assert.IsNotNull(championship.Tracks, "A championship without tracks should return an empty list!");
        Assert.IsEmpty(championship.Tracks, "A championship without tracks should return no track!");
    }

    /// <summary>
    /// Verifies that the newest championship of a game version that is not finished is the running one
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC8")]
    public async Task ChampionshipControllerIsActiveChampionshipReturnsNewestRunningChampionship()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3799);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        ControllerTestData.AddChampionship(gameVersionId);

        var newestChampionshipId = ControllerTestData.AddChampionship(gameVersionId);

        var activeChampionship = await CreateController().IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(newestChampionshipId, activeChampionship, "The newest championship that is not finished should be the running one!");
    }

    /// <summary>
    /// Verifies that a session is assigned to the newest running championship of its game version
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC8")]
    public async Task ChampionshipControllerAddToChampionshipAssignsToNewestRunningChampionship()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3800);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var oldestChampionshipId = ControllerTestData.AddChampionship(gameVersionId);
        var newestChampionshipId = ControllerTestData.AddChampionship(gameVersionId);

        var result = await CreateController().AddToChampionship(sessionId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the session should succeed!");

        var newestTrack = await LoadChampionshipTrackAsync(newestChampionshipId).ConfigureAwait(false);
        var oldestTrack = await LoadChampionshipTrackAsync(oldestChampionshipId).ConfigureAwait(false);

        Assert.AreEqual(sessionId, newestTrack.QualifyingSessionId, "The newest running championship should receive the session!");
        Assert.IsNull(oldestTrack.QualifyingSessionId, "The older championship should not receive the session!");
    }

    /// <summary>
    /// Verifies that a session of an F1 26 game is reported with its running championship
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC9")]
    public async Task ChampionshipControllerIsActiveChampionshipForF126SessionReturnsChampionshipId()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3801);

        var sessionId = ControllerTestData.AddSessionOfTrack(SessionType.Qualifying3, true, gameVersionId, ControllerTestData.TrackId, Formula.F12026);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var activeChampionship = await CreateController().IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(championshipId, activeChampionship, "A session with the F1 26 formula should belong to the running championship!");
    }

    /// <summary>
    /// Verifies that a session of another formula is rejected and nothing is stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC9")]
    public async Task ChampionshipControllerAddToChampionshipForF2SessionReturnsBadRequest()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3802);

        var sessionId = ControllerTestData.AddSessionOfTrack(SessionType.Qualifying3, true, gameVersionId, ControllerTestData.TrackId, Formula.F2);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var result = await CreateController().AddToChampionship(sessionId).ConfigureAwait(false);

        var badRequest = Assert.IsInstanceOfType<BadRequestObjectResult>(result, "A session of another formula should be rejected!");

        Assert.AreEqual(SessionNotEligibleMessage, badRequest.Value, "The answer should carry the not eligible text!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.IsNull(championshipTrack.QualifyingSessionId, "Nothing should be stored!");
    }

    /// <summary>
    /// Verifies that a session of a type without a slot is rejected and nothing is stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC9")]
    public async Task ChampionshipControllerAddToChampionshipForPracticeSessionReturnsBadRequest()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3803);

        var sessionId = ControllerTestData.AddSession(SessionType.Practice1, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var result = await CreateController().AddToChampionship(sessionId).ConfigureAwait(false);

        var badRequest = Assert.IsInstanceOfType<BadRequestObjectResult>(result, "A practice session should be rejected!");

        Assert.AreEqual(SessionNotEligibleMessage, badRequest.Value, "The answer should carry the not eligible text!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.IsNull(championshipTrack.QualifyingSessionId, "Nothing should be stored!");
        Assert.IsNull(championshipTrack.RaceSessionId, "Nothing should be stored!");
    }

    /// <summary>
    /// Verifies that a session of a game version without a running championship is answered with not found
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC10")]
    public async Task ChampionshipControllerAddToChampionshipWithoutRunningChampionshipReturnsNotFound()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3804);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, true, ControllerTestData.TrackId);

        var result = await CreateController().AddToChampionship(sessionId).ConfigureAwait(false);

        var notFound = Assert.IsInstanceOfType<NotFoundObjectResult>(result, "A game version without a running championship should be answered with not found!");

        Assert.AreEqual(NoRunningChampionshipMessage, notFound.Value, "The answer should carry the no running championship text!");
    }

    /// <summary>
    /// Verifies that every slot of a championship track returns the AI difficulty of its own session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC11")]
    public async Task ChampionshipControllerGetReturnsAiDifficultyOfSlotSessions()
    {
        const ushort qualifyingDifficulty = 11;
        const ushort sprintQualifyingDifficulty = 22;
        const ushort sprintDifficulty = 33;
        const ushort raceDifficulty = 44;

        var gameVersionId = ControllerTestData.AddGameVersion(3806);
        var trackId = ControllerTestData.TrackId;

        var qualifyingId = ControllerTestData.AddSessionOfTrack(SessionType.Qualifying3, true, gameVersionId, trackId, Formula.F1Modern, qualifyingDifficulty);
        var sprintQualifyingId = ControllerTestData.AddSessionOfTrack(SessionType.SprintShootout1, true, gameVersionId, trackId, Formula.F1Modern, sprintQualifyingDifficulty);
        var sprintId = ControllerTestData.AddSessionOfTrack(SessionType.Race, true, gameVersionId, trackId, Formula.F1Modern, sprintDifficulty);
        var raceId = ControllerTestData.AddSessionOfTrack(SessionType.Race, true, gameVersionId, trackId, Formula.F1Modern, raceDifficulty);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, qualifyingId, sprintQualifyingId, sprintId, raceId);

        var championship = await GetChampionshipAsync(championshipId).ConfigureAwait(false);

        Assert.HasCount(1, championship.Tracks, "The single track should be returned!");

        var trackData = championship.Tracks[0];

        Assert.AreEqual(qualifyingDifficulty, trackData.QualifyingDifficulty, "The qualifying difficulty should be the one of the qualifying session!");
        Assert.AreEqual(sprintQualifyingDifficulty, trackData.SprintQualifyingDifficulty, "The sprint qualifying difficulty should be the one of the sprint qualifying session!");
        Assert.AreEqual(sprintDifficulty, trackData.SprintDifficulty, "The sprint difficulty should be the one of the sprint session!");
        Assert.AreEqual(raceDifficulty, trackData.RaceDifficulty, "The race difficulty should be the one of the race session!");
    }

    /// <summary>
    /// Verifies that a race followed by a race 2 is stored as the sprint of the championship track
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC13")]
    public async Task ChampionshipControllerAddToChampionshipAssignsRaceBeforeRace2AsSprint()
    {
        var championshipId = AddRaceWeekend(3807, out var race, out _);

        var result = await CreateController().AddToChampionship(race).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the race should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(race, championshipTrack.SprintSessionId, "A race followed by a race 2 should be stored as sprint!");
        Assert.IsNull(championshipTrack.RaceSessionId, "The sprint must not be stored as race!");
    }

    /// <summary>
    /// Verifies that a sprint shootout that was never finished does not make a race a sprint
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC13")]
    public async Task ChampionshipControllerAddToChampionshipIgnoresUnfinishedSprintShootout()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3808);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: false, gameVersionId);

        var raceId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        var result = await CreateController().AddToChampionship(raceId).ConfigureAwait(false);

        Assert.IsInstanceOfType<OkResult>(result, "Adding the race should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(raceId, championshipTrack.RaceSessionId, "A race with an unfinished sprint shootout should be stored as race!");
        Assert.IsNull(championshipTrack.SprintSessionId, "The race must not be stored as sprint!");
    }

    /// <summary>
    /// Verifies that a sprint followed by a race 2 is reported as part of the championship
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC13")]
    public async Task ChampionshipControllerIsSessionInChampionshipActiveReturnsTrueForSprintBeforeRace2()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3809);

        var race = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, null, null, race, null);

        var isActive = await CreateController().IsSessionInChampionshipActive(championshipId, race).ConfigureAwait(false);

        Assert.IsTrue(isActive, "A race in the sprint slot that a race 2 follows should be reported as active!");
    }

    /// <summary>
    /// Verifies that assigning a race 2 moves the race of the race slot to the sprint slot
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC15")]
    public async Task ChampionshipControllerAddToChampionshipMovesRaceToSprintSlotWhenRace2Follows()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3810);

        var race = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        Assert.IsInstanceOfType<OkResult>(await CreateController().AddToChampionship(race).ConfigureAwait(false), "Adding the race should succeed!");

        var race2 = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        Assert.IsInstanceOfType<OkResult>(await CreateController().AddToChampionship(race2).ConfigureAwait(false), "Adding the race 2 should succeed!");

        var championshipTrack = await LoadChampionshipTrackAsync(championshipId).ConfigureAwait(false);

        Assert.AreEqual(race, championshipTrack.SprintSessionId, "The race should move to the sprint slot!");
        Assert.AreEqual(race2, championshipTrack.RaceSessionId, "The race 2 should take the race slot!");
    }

    /// <summary>
    /// Verifies that both races of a sprint weekend are reported as part of the championship after the race 2 was added
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC15")]
    public async Task ChampionshipControllerIsSessionInChampionshipActiveReturnsTrueForBothRacesAfterRace2()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3811);

        var race = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var championshipId = ControllerTestData.AddChampionship(gameVersionId);

        await CreateController().AddToChampionship(race).ConfigureAwait(false);

        var race2 = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        await CreateController().AddToChampionship(race2).ConfigureAwait(false);

        var isRaceActive = await CreateController().IsSessionInChampionshipActive(championshipId, race).ConfigureAwait(false);
        var isRace2Active = await CreateController().IsSessionInChampionshipActive(championshipId, race2).ConfigureAwait(false);

        Assert.IsTrue(isRaceActive, "The race in the sprint slot should be reported as active!");
        Assert.IsTrue(isRace2Active, "The race 2 in the race slot should be reported as active!");
    }

    /// <summary>
    /// Verifies that the tracks of a created championship are stored in the order of the request
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task ChampionshipControllerCreateChampionshipStoresTracksInRequestOrder()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3813);

        // The tracks are added in ascending number order, so the reversed request differs from the database order
        var requestedNumbers = ControllerTestData.AddTracks(ChampionshipTrackCount);

        requestedNumbers.Reverse();

        var result = await CreateController().CreateChampionship(new ChampionshipCreateData
                                                                 {
                                                                     GameVersionId = gameVersionId,
                                                                     Mode = (int)ChampionshipMode.Career,
                                                                     Tracks = requestedNumbers
                                                                 })
                                             .ConfigureAwait(false);

        Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Creating the championship should report success!");

        var storedNumbers = await LoadStoredTrackNumbersAsync(gameVersionId).ConfigureAwait(false);

        Assert.AreSequenceEqual(requestedNumbers, storedNumbers, "The tracks should be stored in the order of the request!");
    }

    /// <summary>
    /// Verifies that a championship marked finished is never the running one
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC8")]
    public async Task ChampionshipControllerIsActiveChampionshipIgnoresFinishedChampionship()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3814);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        var runningChampionshipId = ControllerTestData.AddChampionship(gameVersionId);

        ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, true, ControllerTestData.TrackId);

        var activeChampionship = await CreateController().IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(runningChampionshipId, activeChampionship, "A newer championship marked finished should not be the running one!");
    }

    /// <summary>
    /// Verifies that a session of another formula has no running championship
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC9")]
    public async Task ChampionshipControllerIsActiveChampionshipForF2SessionReturnsZero()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3815);

        var sessionId = ControllerTestData.AddSessionOfTrack(SessionType.Qualifying3, true, gameVersionId, ControllerTestData.TrackId, Formula.F2);

        ControllerTestData.AddChampionship(gameVersionId);

        var activeChampionship = await CreateController().IsActiveChampionship(sessionId).ConfigureAwait(false);

        Assert.AreEqual(0, activeChampionship, "A session of another formula should not belong to a championship!");
    }

    /// <summary>
    /// Verifies that a session of a track the running championship lacks is answered with the track text
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC10")]
    public async Task ChampionshipControllerAddToChampionshipForTrackOutsideChampionshipReturnsNotFound()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3816);

        var sessionId = ControllerTestData.AddSession(SessionType.Qualifying3, isFinished: true, gameVersionId);

        // The running championship holds no track at all
        ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        var result = await CreateController().AddToChampionship(sessionId).ConfigureAwait(false);

        var notFound = Assert.IsInstanceOfType<NotFoundObjectResult>(result, "A track outside the running championship should be answered with not found!");

        Assert.AreEqual(TrackNotInChampionshipMessage, notFound.Value, "The answer should carry the track text, not the no running championship text!");
    }

    /// <summary>
    /// Verifies that the difficulty of every empty slot of a championship track is zero
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC11")]
    public async Task ChampionshipControllerGetReturnsZeroDifficultyForEmptySlots()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3817);

        var championshipId = ControllerTestData.AddChampionshipWithState(gameVersionId, ChampionshipMode.Career, false, null);

        ControllerTestData.AddChampionshipTrack(championshipId, null, null, null, null);

        var championship = await GetChampionshipAsync(championshipId).ConfigureAwait(false);

        Assert.HasCount(1, championship.Tracks, "The single track should be returned!");

        var trackData = championship.Tracks[0];

        Assert.AreEqual(0, trackData.QualifyingDifficulty, "An empty qualifying slot should have difficulty zero!");
        Assert.AreEqual(0, trackData.SprintQualifyingDifficulty, "An empty sprint qualifying slot should have difficulty zero!");
        Assert.AreEqual(0, trackData.SprintDifficulty, "An empty sprint slot should have difficulty zero!");
        Assert.AreEqual(0, trackData.RaceDifficulty, "An empty race slot should have difficulty zero!");
    }

    /// <summary>
    /// Verifies that the seasons of one game version are returned by their database id, whatever order they were inserted in
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC12")]
    public async Task ChampionshipControllerGetOrdersSeasonsOfOneGameVersionById()
    {
        const long lowerId = 9100001;
        const long higherId = 9100002;

        var gameVersionId = ControllerTestData.AddGameVersion(3818);

        // The higher id is inserted first, so the insertion order differs from the id order
        AddChampionshipWithId(higherId, gameVersionId, 2);
        AddChampionshipWithId(lowerId, gameVersionId, 1);

        var championships = await CreateController().Get().ConfigureAwait(false);

        var ids = championships.Where(c => c.ChampionshipId is lowerId or higherId)
                               .Select(c => c.ChampionshipId)

                               .ToList();
        List<long> expectedIds = [lowerId, higherId];

        Assert.AreSequenceEqual(expectedIds, ids, "The seasons should be ordered by their id!");
    }

    /// <summary>
    /// Reads the track numbers of the tracks of the championship of a game version in their stored order
    /// </summary>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>Track numbers</returns>
    private async Task<List<long>> LoadStoredTrackNumbersAsync(long gameVersionId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();
            var trackQuery = dbFactory.GetRepository<TrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipQuery, "Championship query should be resolvable!");
            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");
            Assert.IsNotNull(trackQuery, "Track query should be resolvable!");

            var championship = await championshipQuery.FirstOrDefaultAsync(c => c.GameVersionId == gameVersionId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsNotNull(championship, "The created championship should be stored!");

            var trackIds = await championshipTrackQuery.Where(t => t.ChampionshipId == championship.Id)
                                                       .OrderBy(t => t.Id)
                                                       .Select(t => t.TrackId)
                                                       .ToListAsync(TestContext.CancellationToken)
                                                       .ConfigureAwait(false);

            var numbersById = await trackQuery.Where(t => trackIds.Contains(t.Id))
                                              .ToDictionaryAsync(t => t.Id, t => (long)t.TrackNumber, TestContext.CancellationToken)
                                              .ConfigureAwait(false);

            return [.. trackIds.Select(id => numbersById[id])];
        }
    }

    /// <summary>
    /// Reads the first championship track of a championship
    /// </summary>
    /// <param name="championshipId">Database id of the championship</param>
    /// <returns>Championship track</returns>
    private async Task<ChampionshipTrackEntity> LoadChampionshipTrackAsync(long championshipId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var championshipTrack = await championshipTrackQuery.FirstOrDefaultAsync(t => t.ChampionshipId == championshipId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsNotNull(championshipTrack, "The championship track should be stored!");

            return championshipTrack;
        }
    }

    /// <summary>
    /// Counts the championships stored for a game version
    /// </summary>
    /// <param name="gameVersionId">Database id of the game version</param>
    /// <returns>Number of championships</returns>
    private async Task<int> CountChampionshipsAsync(long gameVersionId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var championshipQuery = dbFactory.GetRepository<ChampionshipRepository>()?.GetQuery();

            Assert.IsNotNull(championshipQuery, "Championship query should be resolvable!");

            return await championshipQuery.CountAsync(c => c.GameVersionId == gameVersionId, TestContext.CancellationToken).ConfigureAwait(false);
        }
    }

    #endregion // Methods
}