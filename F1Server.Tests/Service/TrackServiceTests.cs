using F1Server.Data.ViewData;
using F1Server.Db.Entity;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;
using F1Server.Tests.WebApi.Controllers;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying the track list and the track shapes of the <see cref="TrackService"/>
/// </summary>
[TestClass]
public class TrackServiceTests
{
    #region Constants

    /// <summary>
    /// Length of the synthetic track in meters
    /// </summary>
    private const int TrackLength = 600;

    /// <summary>
    /// Database id of the game version used by the shape tests
    /// </summary>
    private const long GameVersionDbId = 920001;

    #endregion // Constants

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
    /// Loads the track list and returns the entry of one track
    /// </summary>
    /// <param name="trackId">Database id of the track</param>
    /// <returns>Entry of the track</returns>
    private static async Task<TrackViewData> GetTrackEntryAsync(long trackId)
    {
        var tracks = await new TrackService().GetTracksAsync().ConfigureAwait(false);

        Assert.IsNotNull(tracks, "The track list should be returned!");

        var entries = tracks.Where(t => t.TrackId == trackId).ToList();

        Assert.HasCount(1, entries, "The track should be listed exactly once!");

        return entries[0];
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// A track with a stored shape of any game version is flagged
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task TrackServiceGetTracksAsyncTrackWithStoredShapeHasShape()
    {
        var trackId = ControllerTestData.AddTrack();
        var gameVersionId = ControllerTestData.AddGameVersion(3820);

        TrackShapeTestData.StoreTestShape(trackId, gameVersionId);

        var entry = await GetTrackEntryAsync(trackId).ConfigureAwait(false);

        Assert.IsTrue(entry.HasShape, "A track with a stored shape should be flagged!");
    }

    /// <summary>
    /// A track without a stored shape is not flagged although another track has one
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task TrackServiceGetTracksAsyncTrackWithoutShapeHasNoShape()
    {
        var shapeTrackId = ControllerTestData.AddTrack();
        var plainTrackId = ControllerTestData.AddTrack();
        var gameVersionId = ControllerTestData.AddGameVersion(3821);

        TrackShapeTestData.StoreTestShape(shapeTrackId, gameVersionId);

        var shapeEntry = await GetTrackEntryAsync(shapeTrackId).ConfigureAwait(false);
        var plainEntry = await GetTrackEntryAsync(plainTrackId).ConfigureAwait(false);

        Assert.IsTrue(shapeEntry.HasShape, "The track with a stored shape should be flagged!");
        Assert.IsFalse(plainEntry.HasShape, "The track without a stored shape should not be flagged!");
    }

    /// <summary>
    /// A track with shapes of two game versions is listed once and flagged
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task TrackServiceGetTracksAsyncTrackWithShapesOfTwoGameVersionsIsListedOnceWithShape()
    {
        var trackId = ControllerTestData.AddTrack();

        TrackShapeTestData.StoreTestShape(trackId, ControllerTestData.AddGameVersion(3822));
        TrackShapeTestData.StoreTestShape(trackId, ControllerTestData.AddGameVersion(3823));

        var entry = await GetTrackEntryAsync(trackId).ConfigureAwait(false);

        Assert.IsTrue(entry.HasShape, "A track with shapes of two game versions should be flagged!");
    }

    /// <summary>
    /// Verifies that the shape of the most recent game version is returned, regardless of the order the shapes were learned
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task TrackServiceGetLatestTrackShapeReturnsMostRecentGameVersionAsync()
    {
        const long trackDbId = 910006;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var olderGame = ControllerTestData.AddGameVersion(2024);
            var newestGame = ControllerTestData.AddGameVersion(2026);
            var previousGame = ControllerTestData.AddGameVersion(2025);

            TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength, 1000f), olderGame);
            TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength, 3000f), newestGame);
            TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength, 2000f), previousGame);
        }

        var points = await new TrackService().GetLatestTrackShapeAsync(trackDbId).ConfigureAwait(false);

        Assert.IsNotNull(points, "The latest shape must be returned!");
        Assert.HasCount(TrackLength / 5, points, "Every point of the latest shape must be returned!");
        Assert.AreEqual(3300f, points[60].PositionX, 0.5f, "The shape of the newest game must be returned!");
    }

    /// <summary>
    /// Verifies that deleting the shape of a track for one game version removes only that shape and keeps the shape of
    /// the same track for another game version
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task TrackServiceDeleteTrackShapeOtherGameVersionKeepsShapeAsync()
    {
        const long trackDbId = 910007;
        const long otherGameVersionDbId = GameVersionDbId + 1;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId), "The shape of the deleted game version must be stored!");
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), otherGameVersionDbId), "The shape of the other game version must be stored!");
        }

        var trackService = new TrackService();

        var deletedShapes = await trackService.DeleteTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        var deletedPoints = await trackService.GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);
        var keptPoints = await trackService.GetTrackShapeAsync(trackDbId, otherGameVersionDbId).ConfigureAwait(false);

        Assert.AreEqual(1, deletedShapes, "Exactly the shape of the requested game version must be deleted!");
        Assert.IsNull(deletedPoints, "The deleted shape must no longer be found!");
        Assert.IsNotNull(keptPoints, "The shape of another game version must be kept!");
        Assert.HasCount(TrackLength / 5, keptPoints, "Every point of the kept shape must be kept!");
    }

    /// <summary>
    /// Verifies that no latest shape is returned for a track that was not learned yet
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task TrackServiceGetLatestTrackShapeUnknownTrackReturnsNullAsync()
    {
        var points = await new TrackService().GetLatestTrackShapeAsync(919998).ConfigureAwait(false);

        Assert.IsNull(points, "A track without learned shape must not return points!");
    }

    /// <summary>
    /// Verifies that no shape is returned for a track that was not learned yet
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task TrackServiceGetTrackShapeUnknownTrackReturnsNullAsync()
    {
        var points = await new TrackService().GetTrackShapeAsync(919999, GameVersionDbId).ConfigureAwait(false);

        Assert.IsNull(points, "A track without learned shape must not return points!");
    }

    #endregion // Methods
}