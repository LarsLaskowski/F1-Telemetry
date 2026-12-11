using System.Diagnostics;
using System.Globalization;

using F1Server.Core.Observability;
using F1Server.Data;
using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;
using F1Server.WebApi.Controllers;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi.Controllers;

/// <summary>
/// Contains unit tests verifying that the asynchronous actions of the <see cref="TracksController"/> return the tracks
/// together with their session information
/// </summary>
[TestClass]
public class TracksControllerTests
{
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
    private static TracksController CreateController()
    {
        return new TracksController(NullLogger<TracksController>.Instance, new TrackService());
    }

    /// <summary>
    /// Stores a complete straight test shape of a track for a game version
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="gameVersionDbId">Database id of the game version</param>
    private static void StoreTestShape(long trackDbId, long gameVersionDbId)
    {
        const int trackLength = 300;

        var recorder = new TrackShapeRecorder(trackDbId, trackLength);

        foreach (var lapDistance in Enumerable.Range(0, trackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 0f, 0f));
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, recorder, gameVersionDbId), "The test shape must be stored!");
        }
    }

    /// <summary>
    /// Deletes a track shape that was never learned while an activity listener records the activities of the Web API
    /// </summary>
    /// <param name="trackService">Track service of the controller</param>
    /// <returns>Status of the traced deletion</returns>
    private static async Task<ActivityStatusCode> DeleteTrackShapeTracedStatusAsync(TrackService trackService)
    {
        var stoppedActivities = new List<Activity>();

        using (var listener = new ActivityListener
                              {
                                  ShouldListenTo = source => source.Name == AppActivity.ApiSource.Name,
                                  Sample = (ref _) => ActivitySamplingResult.AllData,
                                  ActivityStopped = stoppedActivities.Add
                              })
        {
            ActivitySource.AddActivityListener(listener);

            var controller = new TracksController(NullLogger<TracksController>.Instance, trackService);

            await controller.DeleteTrackShape(771999991L, 771999990L).ConfigureAwait(false);
        }

        return stoppedActivities.Single(activity => activity.OperationName == nameof(TracksController.DeleteTrackShape))
                                .Status;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a track with sessions is returned with its session information and reference lap time
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetReturnsTrackWithSessionInformation()
    {
        var controller = CreateController();

        var tracks = await controller.Get().ConfigureAwait(false);

        Assert.IsNotNull(tracks, "The tracks should be returned!");

        var testTrack = tracks.ToList()
                              .Find(t => t.TrackId == ControllerTestData.TrackId);

        Assert.IsNotNull(testTrack, "The track of the test session should be returned!");
        Assert.AreEqual(ControllerTestData.TrackName, testTrack.TrackName, "The name of the track should be returned!");
        Assert.AreEqual(ControllerTestData.TrackNumber, testTrack.TrackNumber, "The track number should be returned!");
        Assert.IsTrue(testTrack.HasSession, "A track with sessions should be marked as used!");
        Assert.IsGreaterThan(0, testTrack.Sessions, "The sessions of the track should be counted!");
        Assert.AreEqual(TimeSpan.FromMilliseconds(ControllerTestData.ReferenceLapTime).ToString(@"mm\:ss\.fff", CultureInfo.InvariantCulture),
                        testTrack.ReferenceLapTime,
                        "The formatted reference lap time of the track should be returned!");
    }

    /// <summary>
    /// Verifies that a track without sessions is not marked as used
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetMarksTrackWithoutSessionsAsUnused()
    {
        var trackNumbers = ControllerTestData.AddTracks(1);

        var controller = CreateController();

        var tracks = await controller.Get().ConfigureAwait(false);

        Assert.IsNotNull(tracks, "The tracks should be returned!");

        var unusedTrack = tracks.ToList()
                                .Find(t => t.TrackNumber == trackNumbers[0]);

        Assert.IsNotNull(unusedTrack, "The created track should be returned!");
        Assert.IsFalse(unusedTrack.HasSession, "A track without sessions must not be marked as used!");
        Assert.AreEqual(0, unusedTrack.Sessions, "A track without sessions must not count sessions!");
    }

    /// <summary>
    /// Verifies that a single track is returned by its database id
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetTrackReturnsTrackData()
    {
        var controller = CreateController();

        var result = await controller.GetTrack(ControllerTestData.TrackId).ConfigureAwait(false);

        var trackData = (result as OkObjectResult)?.Value as TrackViewData;

        Assert.IsNotNull(trackData, "The requested track should be returned!");
        Assert.AreEqual(ControllerTestData.TrackId, trackData.TrackId, "The returned track should be the requested track!");
        Assert.AreEqual(ControllerTestData.TrackName, trackData.TrackName, "The name of the track should be returned!");
    }

    /// <summary>
    /// Verifies that an unknown track id is answered with not found
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC9")]
    public async Task TracksControllerGetUnknownTrackReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.GetTrack(771999999L).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "An unknown track must be answered with not found!");
    }

    /// <summary>
    /// Verifies that the learned shape of a track is returned for its game version
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetTrackShapeReturnsPoints()
    {
        const long trackDbId = 771900001;
        const long gameVersionDbId = 771900002;
        const int trackLength = 500;

        var recorder = new TrackShapeRecorder(trackDbId, trackLength);

        foreach (var lapDistance in Enumerable.Range(0, trackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 0f, 0f));
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, recorder, gameVersionDbId), "The test shape must be stored!");
        }

        var controller = CreateController();

        var result = await controller.GetTrackShape(trackDbId, gameVersionDbId).ConfigureAwait(false);

        var points = (result as OkObjectResult)?.Value as List<TrackShapePointData>;

        Assert.IsNotNull(points, "The learned shape should be returned!");
        Assert.HasCount(trackLength / 5, points, "Every point of the shape should be returned!");
    }

    /// <summary>
    /// Verifies that the latest learned shape of a track is returned without naming a game version
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetLatestTrackShapeReturnsPoints()
    {
        const long trackDbId = 771900003;
        const int trackLength = 400;

        var recorder = new TrackShapeRecorder(trackDbId, trackLength);

        foreach (var lapDistance in Enumerable.Range(0, trackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 0f, 0f));
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, recorder, 771900004), "The test shape must be stored!");
        }

        var controller = CreateController();

        var result = await controller.GetLatestTrackShape(trackDbId).ConfigureAwait(false);

        var points = (result as OkObjectResult)?.Value as List<TrackShapePointData>;

        Assert.IsNotNull(points, "The learned shape should be returned!");
        Assert.HasCount(trackLength / 5, points, "Every point of the shape should be returned!");
    }

    /// <summary>
    /// Verifies that a track without any learned shape is answered with not found
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetLatestTrackShapeUnknownTrackReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.GetLatestTrackShape(771999996L).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "A track without learned shape must be answered with not found!");
    }

    /// <summary>
    /// Verifies that a track without learned shape is answered with not found
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task TracksControllerGetTrackShapeUnknownTrackReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.GetTrackShape(771999998L, 771999997L).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "A track without learned shape must be answered with not found!");
    }

    /// <summary>
    /// Verifies that deleting an existing shape is answered with no content and removes the shape
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeExistingShapeReturnsNoContent()
    {
        const long trackDbId = 771900011;
        const long gameVersionDbId = 771900012;

        StoreTestShape(trackDbId, gameVersionDbId);

        var controller = CreateController();

        var result = await controller.DeleteTrackShape(trackDbId, gameVersionDbId).ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, gameVersionDbId).ConfigureAwait(false);

        Assert.IsInstanceOfType<NoContentResult>(result, "Deleting an existing shape must be answered with no content!");
        Assert.IsNull(points, "The deleted shape must no longer be found!");
    }

    /// <summary>
    /// Verifies that deleting a shape that was never learned is answered with not found
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeMissingShapeReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.DeleteTrackShape(771999995L, 771999994L).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "Deleting a shape that does not exist must be answered with not found!");
    }

    /// <summary>
    /// Verifies that the second deletion of the same shape is answered with not found, as the first one removed it
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeTwiceReturnsNotFound()
    {
        const long trackDbId = 771900013;
        const long gameVersionDbId = 771900014;

        StoreTestShape(trackDbId, gameVersionDbId);

        var controller = CreateController();

        var firstResult = await controller.DeleteTrackShape(trackDbId, gameVersionDbId).ConfigureAwait(false);

        var secondResult = await controller.DeleteTrackShape(trackDbId, gameVersionDbId).ConfigureAwait(false);

        Assert.IsInstanceOfType<NoContentResult>(firstResult, "The first deletion must remove the shape and be answered with no content!");
        Assert.IsInstanceOfType<NotFoundResult>(secondResult, "The second deletion finds no shape and must be answered with not found!");
    }

    /// <summary>
    /// Verifies that a failed deletion is answered with an internal server error without a body of its own and leaves the
    /// shape
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeFailingDeleteReturnsInternalServerError()
    {
        const long trackDbId = 771900015;
        const long gameVersionDbId = 771900016;

        StoreTestShape(trackDbId, gameVersionDbId);

        var controller = new TracksController(NullLogger<TracksController>.Instance, new FailingTrackService());

        var result = await controller.DeleteTrackShape(trackDbId, gameVersionDbId).ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, gameVersionDbId).ConfigureAwait(false);

        Assert.IsInstanceOfType<StatusCodeResult>(result, "A failed deletion must be answered with a status code without a body of its own!");
        Assert.AreEqual(StatusCodes.Status500InternalServerError, ((StatusCodeResult)result).StatusCode, "A failed deletion must be answered with an internal server error!");
        Assert.IsNotNull(points, "A failed deletion must leave the shape!");
    }

    /// <summary>
    /// Verifies that a deletion logs its request and its result
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeLogsRequestAndResult()
    {
        var logger = new TypedRecordingLogger<TracksController>();

        var controller = new TracksController(logger, new TrackService());

        await controller.DeleteTrackShape(771999993L, 771999992L).ConfigureAwait(false);

        Assert.AreSequenceEqual(["DeletingTrackShape", "TrackShapeDeleted"], logger.EventNames.ToList(), "The deletion must log its request and its result!");
    }

    /// <summary>
    /// Verifies that a failed deletion is traced with an error status
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeFailingDeleteTracesError()
    {
        var status = await DeleteTrackShapeTracedStatusAsync(new FailingTrackService()).ConfigureAwait(false);

        Assert.AreEqual(ActivityStatusCode.Error, status, "A failed deletion must be traced with an error status!");
    }

    /// <summary>
    /// Verifies that a deletion that finds no shape is traced with an ok status, as the deletion itself succeeded
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeMissingShapeTracesOk()
    {
        var status = await DeleteTrackShapeTracedStatusAsync(new TrackService()).ConfigureAwait(false);

        Assert.AreEqual(ActivityStatusCode.Ok, status, "A deletion that finds no shape must be traced with an ok status!");
    }

    /// <summary>
    /// Verifies that a controller without a logger still answers a deletion
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TracksControllerDeleteTrackShapeWithoutLoggerReturnsNotFound()
    {
        var controller = new TracksController(null!, new TrackService());

        var result = await controller.DeleteTrackShape(771999989L, 771999988L).ConfigureAwait(false);

        Assert.IsInstanceOfType<NotFoundResult>(result, "A controller without a logger must still answer a deletion that finds no shape with not found!");
    }

    #endregion // Methods
}