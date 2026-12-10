using System.Globalization;
using System.Text.Json;

using F1Server.Core.Enumerations;
using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Service.Sessions;
using F1Server.WebApi.Controllers;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Contains unit tests verifying that the asynchronous actions of the <see cref="SessionsController"/> read the
/// expected data from the database
/// </summary>
[TestClass]
public class SessionsControllerTests
{
    #region Constants

    /// <summary>
    /// Largest page size accepted by the session list
    /// </summary>
    private const int MaxPageSize = 100;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Serializer options of the Web API, which writes its results with the web defaults
    /// </summary>
    private static readonly JsonSerializerOptions _webApiSerializerOptions = new(JsonSerializerDefaults.Web);

    #endregion // Fields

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
    /// Creates a service provider holding an isolated hybrid cache, so a cached session list does not leak between tests
    /// </summary>
    /// <returns>Service provider</returns>
    private static ServiceProvider CreateProvider()
    {
        return new ServiceCollection().AddHybridCache()
                                      .Services
                                      .BuildServiceProvider();
    }

    /// <summary>
    /// Creates a controller instance with an isolated cache
    /// </summary>
    /// <returns>Controller</returns>
    private static SessionsController CreateController()
    {
        var appData = new F1ServerApplicationData();

        return CreateController(CreateProvider(), appData, new SessionService(appData));
    }

    /// <summary>
    /// Creates a controller instance reading its sessions from the given service and caching them in the hybrid cache of the provider
    /// </summary>
    /// <param name="provider">Service provider holding the hybrid cache</param>
    /// <param name="appData">Application data holding the change counter of the session list</param>
    /// <param name="sessionService">Session service the controller loads the sessions from</param>
    /// <returns>Controller</returns>
    private static SessionsController CreateController(ServiceProvider provider, F1ServerApplicationData appData, SessionService sessionService)
    {
        return new SessionsController(NullLogger<SessionsController>.Instance, provider.GetRequiredService<HybridCache>(), sessionService, appData);
    }

    /// <summary>
    /// Searches a session in the paged session list, so a test does not depend on the page the session ends up on
    /// </summary>
    /// <param name="controller">Controller the session list is read from</param>
    /// <param name="sessionId">Database id of the searched session</param>
    /// <returns>Session, or <see langword="null"/> when the session is not listed</returns>
    private static async Task<SessionViewData?> FindSessionAsync(SessionsController controller, long sessionId)
    {
        var firstPage = await GetPageAsync(controller, 0).ConfigureAwait(false);

        // The walk below is bounded by the total count of the first page, so a regression in the paging cannot turn
        // this helper into an endless loop
        var pageCount = (firstPage.TotalCount + MaxPageSize - 1) / MaxPageSize;

        for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
        {
            var page = pageIndex == 0
                           ? firstPage
                           : await GetPageAsync(controller, pageIndex).ConfigureAwait(false);

            var session = page.Items.Find(s => s.SessionDbId == sessionId);

            if (session != null)
            {
                return session;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a page of the session list and asserts that it was returned as a page result
    /// </summary>
    /// <param name="controller">Controller the page is read from</param>
    /// <param name="pageIndex">Index of the requested page</param>
    /// <returns>Page result</returns>
    private static async Task<PageResultData<SessionViewData>> GetPageAsync(SessionsController controller, int pageIndex)
    {
        var result = await controller.GetSessions(pageIndex, MaxPageSize).ConfigureAwait(false);

        var pageResult = (result.Result as OkObjectResult)?.Value as PageResultData<SessionViewData>;

        Assert.IsNotNull(pageResult, "The session list should return a page result!");

        return pageResult;
    }

    /// <summary>
    /// Reads a single session and asserts that it was returned
    /// </summary>
    /// <param name="sessionId">Database id of the session</param>
    /// <returns>Session</returns>
    private static async Task<SessionViewData> GetSingleSessionAsync(long sessionId)
    {
        var result = await CreateController().GetSession(sessionId).ConfigureAwait(false);

        var session = (result as OkObjectResult)?.Value as SessionViewData;

        Assert.IsNotNull(session, "The requested session should be returned!");

        return session;
    }

    /// <summary>
    /// Reads the sessions of the track of the test data and asserts that they were returned
    /// </summary>
    /// <returns>Sessions of the track</returns>
    private static async Task<List<SessionViewData>> GetSessionsOfTestTrackAsync()
    {
        var result = await CreateController().GetSessionsOfTrack(ControllerTestData.TrackId).ConfigureAwait(false);

        var sessions = (result as OkObjectResult)?.Value as List<SessionViewData>;

        Assert.IsNotNull(sessions, "The sessions of the test track should be returned!");

        return sessions;
    }

    /// <summary>
    /// Reads the time table of a session and asserts that it was returned
    /// </summary>
    /// <param name="sessionId">Database id of the session</param>
    /// <returns>Time table of the session</returns>
    private static async Task<SessionTimeTableViewData> LoadTimeTableAsync(long sessionId)
    {
        var result = await CreateController().LoadSessionTimeTable(sessionId).ConfigureAwait(false);

        var timeTable = (result as OkObjectResult)?.Value as SessionTimeTableViewData;

        Assert.IsNotNull(timeTable, "The time table of the session should be returned!");

        return timeTable;
    }

    /// <summary>
    /// Serializes a value the way the Web API writes it and returns its JSON element
    /// </summary>
    /// <param name="value">Value to serialize</param>
    /// <returns>JSON element of the value</returns>
    private static JsonElement SerializeLikeWebApi(object value)
    {
        return JsonSerializer.SerializeToElement(value, value.GetType(), _webApiSerializerOptions);
    }

    /// <summary>
    /// Collects the property names of a JSON object in ordinal order
    /// </summary>
    /// <param name="element">JSON object</param>
    /// <returns>Property names</returns>
    private static List<string> GetPropertyNames(JsonElement element)
    {
        return [.. element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the session list contains the finished test session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsReturnsFinishedSession()
    {
        var controller = CreateController();
        var result = await controller.GetSessions().ConfigureAwait(false);

        var pageResult = (result.Result as OkObjectResult)?.Value as PageResultData<SessionViewData>;

        Assert.IsNotNull(pageResult, "The action should return a page result!");
        Assert.IsGreaterThan(0, pageResult.TotalCount, "The finished test session should be counted!");

        var testSession = await FindSessionAsync(controller, ControllerTestData.SessionId).ConfigureAwait(false);

        Assert.IsNotNull(testSession, "The finished test session should be part of the session list!");
        Assert.AreEqual(ControllerTestData.TrackName, testSession.Track, "The track name of the test session should be returned!");
        Assert.AreEqual(ControllerTestData.GameVersionName, testSession.GameVersion, "The game version name of the test session should be returned!");
        Assert.AreEqual(ControllerTestData.ParticipantCount, testSession.Cars, "The number of active cars of the test session should be returned!");
    }

    /// <summary>
    /// Verifies that the requested page size limits the number of returned sessions
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsRespectsPageSize()
    {
        var controller = CreateController();
        var result = await controller.GetSessions(pageIndex: 0, pageSize: 1).ConfigureAwait(false);

        var pageResult = (result.Result as OkObjectResult)?.Value as PageResultData<SessionViewData>;

        Assert.IsNotNull(pageResult, "The action should return a page result!");
        Assert.HasCount(1, pageResult.Items, "A page size of one should return a single session!");
    }

    /// <summary>
    /// Verifies that the race preceding a second race at the same track is reported as sprint race
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsReportsRaceBeforeSecondRaceAsSprint()
    {
        // A dedicated game version keeps the sprint detection limited to the sessions of this test
        var gameVersionId = ControllerTestData.AddGameVersion(3771003);

        var sprintSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);
        var raceSessionId = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        var controller = CreateController();
        var sprintSession = await FindSessionAsync(controller, sprintSessionId).ConfigureAwait(false);
        var raceSession = await FindSessionAsync(controller, raceSessionId).ConfigureAwait(false);

        Assert.IsNotNull(sprintSession, "The race preceding the second race should be part of the session list!");
        Assert.IsNotNull(raceSession, "The second race should be part of the session list!");
        Assert.AreEqual(SessionType.Sprint, sprintSession.SessionType, "The race preceding a second race should be reported as sprint race!");
        Assert.AreEqual(SessionType.Race2, raceSession.SessionType, "The second race should keep its session type!");
    }

    /// <summary>
    /// Verifies that a race preceded by a sprint shootout is reported as sprint race in the session list
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsReportsRaceAfterSprintShootoutAsSprint()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771004);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var controller = CreateController();
        var raceSession = await FindSessionAsync(controller, raceSessionId).ConfigureAwait(false);

        Assert.IsNotNull(raceSession, "The race session should be part of the session list!");
        Assert.AreEqual(SessionType.Sprint, raceSession.SessionType, "A race preceded by a sprint shootout should be reported as sprint race!");
    }

    /// <summary>
    /// Verifies that a page size above the allowed maximum is rejected
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsWithTooLargePageSizeReturnsBadRequest()
    {
        var controller = CreateController();
        var result = await controller.GetSessions(pageIndex: 0, pageSize: MaxPageSize + 1).ConfigureAwait(false);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result, "A page size above the maximum should be rejected!");
    }

    /// <summary>
    /// Verifies that a page behind the last session is returned empty while the total count stays complete
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsBehindLastPageReturnsEmptyPage()
    {
        var controller = CreateController();
        var result = await controller.GetSessions(pageIndex: 100000, pageSize: 15).ConfigureAwait(false);

        var pageResult = (result.Result as OkObjectResult)?.Value as PageResultData<SessionViewData>;

        Assert.IsNotNull(pageResult, "The action should return a page result!");
        Assert.IsEmpty(pageResult.Items, "A page behind the last session must not contain sessions!");
        Assert.IsGreaterThan(0, pageResult.TotalCount, "The total count should stay complete on a page behind the last session!");
    }

    /// <summary>
    /// Verifies that invalid paging parameters are rejected before the database is queried
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsWithInvalidPagingReturnsBadRequest()
    {
        var controller = CreateController();
        var result = await controller.GetSessions(pageIndex: -1).ConfigureAwait(false);

        Assert.IsInstanceOfType<BadRequestObjectResult>(result.Result, "A negative page index should be rejected!");
    }

    /// <summary>
    /// Verifies that the session count includes the finished test session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsCountCountsFinishedSessions()
    {
        var controller = CreateController();
        var sessionCount = await controller.GetSessionsCount().ConfigureAwait(false);

        Assert.IsGreaterThan(0, sessionCount, "The finished test session should be counted!");
    }

    /// <summary>
    /// Verifies that the id of a finished session is returned as last finished session
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetLastFinishedSessionReturnsSessionId()
    {
        var controller = CreateController();
        var lastFinishedSession = await controller.GetLastFinishedSession().ConfigureAwait(false);

        Assert.IsGreaterThanOrEqualTo(ControllerTestData.SessionId, lastFinishedSession, "The last finished session should not be older than the finished test session!");
    }

    /// <summary>
    /// Verifies that a single session is returned with its joined track, game version and weather data
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionReturnsSessionData()
    {
        var controller = CreateController();
        var result = await controller.GetSession(ControllerTestData.SessionId).ConfigureAwait(false);

        var session = (result as OkObjectResult)?.Value as SessionViewData;

        Assert.IsNotNull(session, "The test session should be returned!");
        Assert.AreEqual(ControllerTestData.SessionId, session.SessionDbId, "The returned session should be the requested session!");
        Assert.AreEqual(ControllerTestData.TrackName, session.Track, "The track name of the test session should be returned!");
        Assert.AreEqual(WeatherCondition.Clear, session.Weather, "The weather of the session attributes should be returned!");
    }

    /// <summary>
    /// Verifies that a race preceded by a sprint shootout is reported as sprint race
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionReportsRaceAfterSprintShootoutAsSprint()
    {
        // A dedicated game version keeps the sprint detection limited to the sessions of this test
        var gameVersionId = ControllerTestData.AddGameVersion(3771001);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var controller = CreateController();
        var result = await controller.GetSession(raceSessionId).ConfigureAwait(false);

        var session = (result as OkObjectResult)?.Value as SessionViewData;

        Assert.IsNotNull(session, "The race session should be returned!");
        Assert.AreEqual(SessionType.Sprint, session.SessionType, "A race preceded by a sprint shootout should be reported as sprint race!");
    }

    /// <summary>
    /// Verifies that a race without a preceding sprint shootout keeps its session type
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionKeepsRaceWithoutSprintShootout()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771002);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var controller = CreateController();
        var result = await controller.GetSession(raceSessionId).ConfigureAwait(false);

        var session = (result as OkObjectResult)?.Value as SessionViewData;

        Assert.IsNotNull(session, "The race session should be returned!");
        Assert.AreEqual(SessionType.Race, session.SessionType, "A race without a preceding sprint shootout should stay a race!");
    }

    /// <summary>
    /// Verifies that a missing session id is answered with a not found result
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionWithoutIdReturnsNotFound()
    {
        var controller = CreateController();
        var result = await controller.GetSession(null).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "A missing session id should be answered with not found!");
    }

    /// <summary>
    /// Verifies that the sessions of a track are returned
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetSessionsOfTrackReturnsSessionsOfTrack()
    {
        var controller = CreateController();
        var result = await controller.GetSessionsOfTrack(ControllerTestData.TrackId).ConfigureAwait(false);

        var sessions = (result as OkObjectResult)?.Value as List<SessionViewData>;

        Assert.IsNotNull(sessions, "The sessions of the test track should be returned!");
        Assert.Contains(ControllerTestData.SessionId,
                        sessions.Select(s => s.SessionDbId).ToList(),
                        "The test session should be part of the sessions of its track!");
    }

    /// <summary>
    /// Verifies that the fastest lap of a session is returned with its driver
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetFastestLapOfSessionReturnsFastestLap()
    {
        var controller = CreateController();
        var result = await controller.GetFastestLapOfSession(ControllerTestData.SessionId).ConfigureAwait(false);

        var fastestLap = (result as OkObjectResult)?.Value as FastestLapViewData;

        Assert.IsNotNull(fastestLap, "The fastest lap of the test session should be returned!");
        Assert.AreEqual(ControllerTestData.FastestLapTime, fastestLap.LapTime, "The faster of both laps should be returned!");
        Assert.AreEqual(ControllerTestData.HumanDriverName, fastestLap.DriverName, "The fastest lap should be assigned to the human test driver!");
    }

    /// <summary>
    /// Verifies that all laps of a session are returned ordered by their lap time
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerGetFastestLapsOfSessionReturnsLapsOrderedByLapTime()
    {
        var controller = CreateController();
        var result = await controller.GetFastestLapsOfSession(ControllerTestData.SessionId).ConfigureAwait(false);

        var fastestLaps = (result as OkObjectResult)?.Value as List<FastestLapViewData>;

        Assert.IsNotNull(fastestLaps, "The laps of the test session should be returned!");
        Assert.HasCount(2, fastestLaps, "Both laps of the test session should be returned!");
        Assert.AreEqual(ControllerTestData.FastestLapTime, fastestLaps[0].LapTime, "The fastest lap should be returned first!");
        Assert.AreEqual(ControllerTestData.SlowerLapTime, fastestLaps[1].LapTime, "The slower lap should be returned last!");
    }

    /// <summary>
    /// Verifies that the time table of a session contains its drivers and their final classification
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerLoadSessionTimeTableReturnsDriversAndTimeTable()
    {
        var controller = CreateController();
        var result = await controller.LoadSessionTimeTable(ControllerTestData.SessionId).ConfigureAwait(false);

        var timeTable = (result as OkObjectResult)?.Value as SessionTimeTableViewData;

        Assert.IsNotNull(timeTable, "The time table of the test session should be returned!");
        Assert.HasCount(ControllerTestData.ParticipantCount, timeTable.Drivers, "Every participant of the test session should be listed!");
        Assert.HasCount(ControllerTestData.ParticipantCount, timeTable.TimeTable, "Every final classification of the test session should be listed!");
        Assert.Contains(ControllerTestData.HumanDriverName,
                        timeTable.Drivers.Select(d => d.DriverName).ToList(),
                        "The human test driver should be listed!");
    }

    /// <summary>
    /// Verifies that deleting a session removes the session and its participants, laps and telemetry
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerDeleteSessionRemovesSessionGraph()
    {
        var sessionId = ControllerTestData.AddDeletableSession(out var sessionCode);

        var controller = CreateController();
        var result = await controller.DeleteSession(sessionId, sessionCode).ConfigureAwait(false);

        Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Deleting the session should report success!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            Assert.IsNotNull(sessionQuery, "Session query should be resolvable!");

            var isSessionPresent = await sessionQuery.AnyAsync(s => s.Id == sessionId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsFalse(isSessionPresent, "The deleted session must no longer be stored!");

            var participantQuery = dbFactory.GetRepository<ParticipantRepository>()?.GetQuery();

            Assert.IsNotNull(participantQuery, "Participant query should be resolvable!");

            var isParticipantPresent = await participantQuery.AnyAsync(p => p.SessionId == sessionId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsFalse(isParticipantPresent, "The participants of the deleted session must no longer be stored!");
        }
    }

    /// <summary>
    /// Verifies that an unknown session code leaves the session untouched
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task SessionsControllerDeleteSessionWithWrongCodeKeepsSession()
    {
        var controller = CreateController();
        var result = await controller.DeleteSession(ControllerTestData.SessionId, ControllerTestData.SessionCode + 1UL).ConfigureAwait(false);

        Assert.IsFalse((result as OkObjectResult)?.Value as bool?, "A session code that does not match must not delete the session!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();

            Assert.IsNotNull(sessionQuery, "Session query should be resolvable!");

            var isSessionPresent = await sessionQuery.AnyAsync(s => s.Id == ControllerTestData.SessionId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsTrue(isSessionPresent, "The test session should still be stored!");
        }
    }

    /// <summary>
    /// Verifies that a failed load of the session list is answered with an empty page and not cached
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task SessionsControllerGetSessionsAfterFailedLoadLoadsAgain()
    {
        var appData = new F1ServerApplicationData();
        var sessionService = new FailingSessionService(appData, 1);

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, sessionService);

            var failedPage = await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.IsEmpty(failedPage.Items, "A failed load must be answered with an empty page!");
            Assert.AreEqual(0, failedPage.TotalCount, "A failed load must be answered with an empty total count!");

            var recoveredPage = await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.IsGreaterThan(0, recoveredPage.TotalCount, "The request after a failed load must load the finished sessions again!");
            Assert.AreEqual(2, sessionService.LoadCount, "The request after a failed load must load again!");

            await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.AreEqual(2, sessionService.LoadCount, "The list loaded after the failure must be cached!");
        }
    }

    /// <summary>
    /// Verifies that two requests with an unchanged session list version load the session list once
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task SessionsControllerGetSessionsTwiceLoadsOnce()
    {
        var appData = new F1ServerApplicationData();
        var sessionService = new FailingSessionService(appData, 0);

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, sessionService);

            var firstPage = await GetPageAsync(controller, 0).ConfigureAwait(false);
            var secondPage = await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.AreEqual(1, sessionService.LoadCount, "The session list must be loaded once while its version is unchanged!");
            Assert.IsGreaterThan(0, secondPage.TotalCount, "The cached session list must contain the finished sessions!");
            Assert.AreEqual(firstPage.TotalCount, secondPage.TotalCount, "The cached session list must equal the loaded one!");
            Assert.AreEqual(firstPage.Items[0].SessionDbId, secondPage.Items[0].SessionDbId, "The cached session list must keep its order!");
        }
    }

    /// <summary>
    /// Verifies that a session finished after the list was cached shows up once the list was invalidated
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task SessionsControllerGetSessionsAfterInvalidationReturnsFinishedSession()
    {
        var appData = new F1ServerApplicationData();
        var gameVersionId = ControllerTestData.AddGameVersion(3771005);

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, new SessionService(appData));

            var cachedPage = await GetPageAsync(controller, 0).ConfigureAwait(false);
            var finishedSessionId = ControllerTestData.AddSession(SessionType.Qualifying1, isFinished: true, gameVersionId);

            appData.InvalidateSessionList();

            var reloadedPage = await GetPageAsync(controller, 0).ConfigureAwait(false);
            var finishedSession = await FindSessionAsync(controller, finishedSessionId).ConfigureAwait(false);

            Assert.AreEqual(cachedPage.TotalCount + 1, reloadedPage.TotalCount, "The list must be loaded again after the invalidation!");
            Assert.IsNotNull(finishedSession, "The session finished in between must be part of the reloaded list!");
        }
    }

    /// <summary>
    /// Verifies that the cache holds one session list entry, whatever the number of invalidations
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task SessionsControllerGetSessionsAfterInvalidationsHoldsOneEntry()
    {
        const int invalidationRounds = 3;

        var appData = new F1ServerApplicationData();

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, new SessionService(appData));
            var memoryCache = (MemoryCache)provider.GetRequiredService<IMemoryCache>();

            for (var round = 0; round < invalidationRounds; round++)
            {
                await GetPageAsync(controller, 0).ConfigureAwait(false);

                appData.InvalidateSessionList();
            }

            await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.AreEqual(1, memoryCache.Count, "The cache must hold one session list entry, whatever the number of invalidations!");
        }
    }

    /// <summary>
    /// Verifies that deleting a session increments the session list version once
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task SessionsControllerDeleteSessionInvalidatesSessionList()
    {
        var sessionId = ControllerTestData.AddDeletableSession(out var sessionCode);
        var appData = new F1ServerApplicationData();

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, new SessionService(appData));

            var result = await controller.DeleteSession(sessionId, sessionCode).ConfigureAwait(false);

            Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Deleting the session should report success!");
            Assert.AreEqual(1L, appData.SessionListVersion, "Deleting a session must increment the session list version once!");
        }
    }

    /// <summary>
    /// Verifies that a delete matching no session leaves the session list version unchanged
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task SessionsControllerDeleteSessionWithWrongCodeKeepsSessionListVersion()
    {
        var appData = new F1ServerApplicationData();

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, new SessionService(appData));

            var result = await controller.DeleteSession(ControllerTestData.SessionId, ControllerTestData.SessionCode + 1UL).ConfigureAwait(false);

            Assert.IsFalse((result as OkObjectResult)?.Value as bool?, "A session code that does not match must not delete the session!");
            Assert.AreEqual(0L, appData.SessionListVersion, "A delete matching no session must not change the session list version!");
        }
    }

    /// <summary>
    /// Verifies that a failed load does not store an entry and that a cache hit returns a copy of the list
    /// (plan facts 13 and 15)
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task SessionsControllerHybridCacheFailedLoadStoresNothingAndHitReturnsCopy()
    {
        var appData = new F1ServerApplicationData();
        var sessionService = new FailingSessionService(appData, 1);

        using (var provider = CreateProvider())
        {
            var controller = CreateController(provider, appData, sessionService);
            var memoryCache = (MemoryCache)provider.GetRequiredService<IMemoryCache>();

            await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.AreEqual(0, memoryCache.Count, "A failed load must store nothing!");

            var loadedPage = await GetPageAsync(controller, 0).ConfigureAwait(false);
            var hitPage = await GetPageAsync(controller, 0).ConfigureAwait(false);

            Assert.AreEqual(1, memoryCache.Count, "The loaded list must be stored as one entry!");
            Assert.AreEqual(2, sessionService.LoadCount, "The hit must not load again!");
            Assert.AreNotSame(loadedPage.Items[0], hitPage.Items[0], "A hit must return a copy, not the loaded instance!");
            Assert.AreEqual(loadedPage.Items[0].SessionDbId, hitPage.Items[0].SessionDbId, "The copy must keep the session id!");
            Assert.AreEqual(loadedPage.Items[0].Track, hitPage.Items[0].Track, "The copy must keep the track!");
            Assert.AreEqual(loadedPage.Items[0].GameVersion, hitPage.Items[0].GameVersion, "The copy must keep the game version!");
            Assert.AreEqual(loadedPage.Items[0].Cars, hitPage.Items[0].Cars, "The copy must keep the number of cars!");
            Assert.AreEqual(loadedPage.Items[0].SessionType, hitPage.Items[0].SessionType, "The copy must keep the session type!");
            Assert.AreEqual(loadedPage.Items[0].Weather, hitPage.Items[0].Weather, "The copy must keep the weather!");
        }
    }

    /// <summary>
    /// Verifies that the sessions of a track carry their game version and track like a list item, and no session code
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task SessionsControllerGetSessionsOfTrackReturnsGameVersionAndTrack()
    {
        var sessions = await GetSessionsOfTestTrackAsync().ConfigureAwait(false);

        var testSession = sessions.Find(s => s.SessionDbId == ControllerTestData.SessionId);

        Assert.IsNotNull(testSession, "The test session should be part of the sessions of its track!");
        Assert.AreEqual(ControllerTestData.GameVersionId, testSession.GameVersionId, "The game version id of the session should be returned!");
        Assert.AreEqual(ControllerTestData.TrackId, testSession.TrackId, "The track id of the session should be returned!");

        var json = SerializeLikeWebApi(testSession).GetRawText();

        Assert.DoesNotContain(ControllerTestData.SessionCode.ToString(CultureInfo.InvariantCulture), json, "The sessions of a track must not return the session code!");
    }

    /// <summary>
    /// Verifies that deleting a session held by championship slots deletes it and empties exactly the slots that held it
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task SessionsControllerDeleteSessionInChampionshipEmptiesSlotAndDeletes()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771010);
        var sessionId = ControllerTestData.AddDeletableSession(out var sessionCode);
        var otherSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);
        var championshipId = ControllerTestData.AddChampionship(gameVersionId);
        var firstTrackId = ControllerTestData.AddChampionshipTrack(championshipId, sessionId, null, otherSessionId, sessionId);
        var secondTrackId = ControllerTestData.AddChampionshipTrack(championshipId, null, sessionId, null, otherSessionId);

        var result = await CreateController().DeleteSession(sessionId, sessionCode).ConfigureAwait(false);

        Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Deleting a session held by a championship slot should report success!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(sessionQuery, "Session query should be resolvable!");
            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var isSessionPresent = await sessionQuery.AnyAsync(s => s.Id == sessionId, TestContext.CancellationToken).ConfigureAwait(false);
            var firstTrack = await championshipTrackQuery.AsNoTracking().FirstAsync(t => t.Id == firstTrackId, TestContext.CancellationToken).ConfigureAwait(false);
            var secondTrack = await championshipTrackQuery.AsNoTracking().FirstAsync(t => t.Id == secondTrackId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsFalse(isSessionPresent, "The deleted session must no longer be stored!");
            Assert.IsNull(firstTrack.QualifyingSessionId, "The qualifying slot that held the deleted session must be empty!");
            Assert.IsNull(firstTrack.RaceSessionId, "The race slot that held the deleted session must be empty!");
            Assert.AreEqual(otherSessionId, firstTrack.SprintSessionId, "A slot holding another session must keep it!");
            Assert.IsNull(secondTrack.SprintQualifyingSessionId, "The sprint qualifying slot that held the deleted session must be empty!");
            Assert.AreEqual(otherSessionId, secondTrack.RaceSessionId, "A slot of another championship track holding another session must keep it!");
        }
    }

    /// <summary>
    /// Verifies that deleting a session held by the sprint slot of a championship track deletes it and empties that slot
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task SessionsControllerDeleteSessionInSprintSlotEmptiesSlotAndDeletes()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771011);
        var sessionId = ControllerTestData.AddDeletableSession(out var sessionCode);
        var otherSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);
        var championshipId = ControllerTestData.AddChampionship(gameVersionId);
        var trackId = ControllerTestData.AddChampionshipTrack(championshipId, otherSessionId, null, sessionId, null);

        var result = await CreateController().DeleteSession(sessionId, sessionCode).ConfigureAwait(false);

        Assert.IsTrue((result as OkObjectResult)?.Value as bool?, "Deleting a session held by a sprint slot should report success!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var sessionQuery = dbFactory.GetRepository<SessionRepository>()?.GetQuery();
            var championshipTrackQuery = dbFactory.GetRepository<ChampionshipTrackRepository>()?.GetQuery();

            Assert.IsNotNull(sessionQuery, "Session query should be resolvable!");
            Assert.IsNotNull(championshipTrackQuery, "Championship track query should be resolvable!");

            var isSessionPresent = await sessionQuery.AnyAsync(s => s.Id == sessionId, TestContext.CancellationToken).ConfigureAwait(false);
            var track = await championshipTrackQuery.AsNoTracking().FirstAsync(t => t.Id == trackId, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsFalse(isSessionPresent, "The deleted session must no longer be stored!");
            Assert.IsNull(track.SprintSessionId, "The sprint slot that held the deleted session must be empty!");
            Assert.AreEqual(otherSessionId, track.QualifyingSessionId, "A slot holding another session must keep it!");
        }
    }

    /// <summary>
    /// Verifies that a single race followed by a race 2 is reported as sprint race
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task SessionsControllerGetSessionReportsRaceBeforeSecondRaceAsSprint()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771006);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        var session = await GetSingleSessionAsync(raceSessionId).ConfigureAwait(false);

        Assert.AreEqual(SessionType.Sprint, session.SessionType, "A race followed by a race 2 should be reported as sprint race!");
    }

    /// <summary>
    /// Verifies that a single race 2 after a sprint shootout keeps its session type
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task SessionsControllerGetSessionKeepsRace2AfterSprintShootout()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771007);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var race2SessionId = ControllerTestData.AddSession(SessionType.Race2, isFinished: true, gameVersionId);

        var session = await GetSingleSessionAsync(race2SessionId).ConfigureAwait(false);

        Assert.AreEqual(SessionType.Race2, session.SessionType, "A race 2 after a sprint shootout must keep its session type!");
    }

    /// <summary>
    /// Verifies that an unfinished sprint shootout does not mark a single race as sprint race
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task SessionsControllerGetSessionIgnoresUnfinishedSprintShootout()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771008);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: false, gameVersionId);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var session = await GetSingleSessionAsync(raceSessionId).ConfigureAwait(false);

        Assert.AreEqual(SessionType.Race, session.SessionType, "An unfinished sprint shootout must not mark a race as sprint race!");
    }

    /// <summary>
    /// Verifies that a race preceded by a sprint shootout is reported as sprint race in the sessions of its track
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task SessionsControllerGetSessionsOfTrackReportsRaceAfterSprintShootoutAsSprint()
    {
        var gameVersionId = ControllerTestData.AddGameVersion(3771009);

        ControllerTestData.AddSession(SessionType.SprintShootout1, isFinished: true, gameVersionId);

        var raceSessionId = ControllerTestData.AddSession(SessionType.Race, isFinished: true, gameVersionId);

        var sessions = await GetSessionsOfTestTrackAsync().ConfigureAwait(false);

        var raceSession = sessions.Find(s => s.SessionDbId == raceSessionId);

        Assert.IsNotNull(raceSession, "The race should be part of the sessions of its track!");
        Assert.AreEqual(SessionType.Sprint, raceSession.SessionType, "A race preceded by a sprint shootout should be reported as sprint race!");
    }

    /// <summary>
    /// Verifies that the time table is ordered by the finish position, not by the order of the participants
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC10")]
    public async Task SessionsControllerLoadSessionTimeTableOrdersTimeTableByFinishPosition()
    {
        var sessionId = ControllerTestData.AddRaceSession();

        ControllerTestData.AddClassifiedParticipant(sessionId, "Time Table Second", 2, 3, 250.5, ControllerTestData.SlowerLapTime);
        ControllerTestData.AddClassifiedParticipant(sessionId, "Time Table First", 1, 3, 245.25, ControllerTestData.FastestLapTime);
        ControllerTestData.AddClassifiedParticipant(sessionId, "Time Table Third", 3, 3, 260.75, ControllerTestData.SlowerLapTime);

        var timeTable = await LoadTimeTableAsync(sessionId).ConfigureAwait(false);

        Assert.AreSequenceEqual(new List<int>
                                {
                                    1,
                                    2,
                                    3
                                },
                                [.. timeTable.TimeTable.Select(f => f.FinishPosition)],
                                "The time table should be ordered by the finish position ascending!");
    }

    /// <summary>
    /// Verifies that the time table serializes only the fields it fills
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC10")]
    public async Task SessionsControllerLoadSessionTimeTableSerializesOnlyFilledFields()
    {
        var timeTable = await LoadTimeTableAsync(ControllerTestData.SessionId).ConfigureAwait(false);

        var json = SerializeLikeWebApi(timeTable);

        Assert.AreSequenceEqual(new List<string>
                                {
                                    "drivers",
                                    "timeTable"
                                },
                                GetPropertyNames(json),
                                "The time table should only serialize its drivers and its time table!");
        Assert.AreSequenceEqual(new List<string>
                                {
                                    "arrayIndex",
                                    "carNumber",
                                    "driverName",
                                    "nationality",
                                    "participantId",
                                    "teamName"
                                },
                                GetPropertyNames(json.GetProperty("drivers")[0]),
                                "A driver of the time table should only serialize the fields that are filled!");
    }

    #endregion // Methods
}