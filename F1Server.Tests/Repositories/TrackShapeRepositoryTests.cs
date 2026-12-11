using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Tracks;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Contains tests verifying that learned track shapes are stored through the <see cref="TrackShapeRepository"/>
/// and read back by the <see cref="TrackService"/>
/// </summary>
[TestClass]
public class TrackShapeRepositoryTests
{
    #region Constants

    /// <summary>
    /// Length of the synthetic track in meters
    /// </summary>
    private const int TrackLength = 600;

    /// <summary>
    /// Database id of the game version used by the tests
    /// </summary>
    private const long GameVersionDbId = 920001;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a recorder with a completely covered straight track along the X axis
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <returns>Recorder with a complete shape</returns>
    private static TrackShapeRecorder CreateCompleteRecorder(long trackDbId)
    {
        var recorder = new TrackShapeRecorder(trackDbId, TrackLength);

        foreach (var lapDistance in Enumerable.Range(0, TrackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, lapDistance, 1f, 0f));
        }

        Assert.IsTrue(recorder.Builder.IsComplete, "The synthetic recorder must be complete!");

        return recorder;
    }

    /// <summary>
    /// Creates a recorder with a straight track along the X axis that starts at the given position
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="startX">World position X of the start/finish line</param>
    /// <returns>Recorder with a complete shape</returns>
    private static TrackShapeRecorder CreateCompleteRecorder(long trackDbId, float startX)
    {
        var recorder = new TrackShapeRecorder(trackDbId, TrackLength);

        foreach (var lapDistance in Enumerable.Range(0, TrackLength))
        {
            recorder.Builder.AddSample(new TrackShapeSample(lapDistance, startX + lapDistance, 1f, 0f));
        }

        return recorder;
    }

    /// <summary>
    /// Adds a game version to the database
    /// </summary>
    /// <param name="dbFactory">Database factory</param>
    /// <param name="version">Year of the game</param>
    /// <returns>Database id of the game version</returns>
    private static long AddGameVersion(RepositoryFactory dbFactory, int version)
    {
        var gameVersion = new GameVersionEntity
                          {
                              Version = version,
                              Name = $"F1 {version}",
                              MajorVersion = 1,
                              MinorVersion = 0
                          };

        Assert.IsTrue(dbFactory.GetRepository<GameVersionRepository>()?.Add(gameVersion), "The game version could not be added!");

        return gameVersion.Id;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a complete shape is stored with all points and is read back ordered from the start/finish line
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task TrackShapeStorageStoreShapeCompleteRecorderStoresAllPointsAsync()
    {
        const long trackDbId = 910001;

        bool isStored;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            isStored = TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), GameVersionDbId);
        }

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsTrue(isStored, "A complete shape must be stored!");
        Assert.IsNotNull(points, "A stored shape must be read back!");
        Assert.HasCount(TrackLength / 5, points, "Every point of the shape must be stored!");

        List<int> expectedIndexes = [.. Enumerable.Range(0, TrackLength / 5)];

        Assert.AreSequenceEqual(expectedIndexes, [.. points.Select(point => point.PointIndex)], "The points must be read back ordered from the start/finish line!");
        Assert.AreEqual(300f, points[60].PositionX, 0.5f, "The position of the points must be stored!");
    }

    /// <summary>
    /// Verifies that the stored shape carries the meta data of the recording
    /// </summary>
    [TestMethod]
    public void TrackShapeStorageStoreShapeCompleteRecorderStoresMetaData()
    {
        const long trackDbId = 910002;

        var recorder = CreateCompleteRecorder(trackDbId);

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            TrackShapeStorage.StoreShape(dbFactory, recorder, GameVersionDbId);

            var shape = dbFactory.GetRepository<TrackShapeRepository>()
                                 ?.GetQuery()
                                 ?.FirstOrDefault(s => s.TrackId == trackDbId && s.GameVersionId == GameVersionDbId);

            Assert.IsNotNull(shape, "The stored shape must be found by track and game version!");
            Assert.AreEqual(TrackLength, shape.TrackLength, "The track length must be stored!");
            Assert.AreEqual(TrackShapeBuilder.DefaultPointSpacing, shape.PointSpacing, "The point spacing must be stored!");
            Assert.AreEqual(recorder.Builder.SampleCount, shape.SampleCount, "The number of positions must be stored!");
        }
    }

    /// <summary>
    /// Verifies that an existing shape is not overwritten by a later session
    /// </summary>
    [TestMethod]
    public void TrackShapeStorageStoreShapeExistingShapeReturnsFalse()
    {
        const long trackDbId = 910003;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var isFirstStored = TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), GameVersionDbId);

            var isSecondStored = TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), GameVersionDbId);

            Assert.IsTrue(isFirstStored, "The first shape must be stored!");
            Assert.IsFalse(isSecondStored, "An existing shape must not be stored a second time!");
            Assert.AreEqual(1, dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery()?.Count(s => s.TrackId == trackDbId), "Only one shape per track and game version must exist!");
        }
    }

    /// <summary>
    /// Verifies that the same track gets an own shape for every game version, because the world coordinates may change
    /// </summary>
    [TestMethod]
    public void TrackShapeStorageExistsShapeOtherGameVersionReturnsFalse()
    {
        const long trackDbId = 910004;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), GameVersionDbId);

            var existsForGameVersion = TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId);
            var existsForOtherGameVersion = TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId + 1);

            Assert.IsTrue(existsForGameVersion, "The shape must exist for the recorded game version!");
            Assert.IsFalse(existsForOtherGameVersion, "The shape must not exist for another game version!");
        }
    }

    /// <summary>
    /// Verifies that an incompletely covered lap is not stored
    /// </summary>
    [TestMethod]
    public void TrackShapeStorageStoreShapeIncompleteRecorderReturnsFalse()
    {
        const long trackDbId = 910005;

        var recorder = new TrackShapeRecorder(trackDbId, TrackLength);

        recorder.Builder.AddSample(new TrackShapeSample(10f, 10f, 1f, 0f));

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var isStored = TrackShapeStorage.StoreShape(dbFactory, recorder, GameVersionDbId);

            Assert.IsFalse(isStored, "An incomplete shape must not be stored!");
            Assert.IsFalse(TrackShapeStorage.ExistsShape(dbFactory, trackDbId, GameVersionDbId), "No shape must exist after an incomplete recording!");
        }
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
            var olderGame = AddGameVersion(dbFactory, 2024);
            var newestGame = AddGameVersion(dbFactory, 2026);
            var previousGame = AddGameVersion(dbFactory, 2025);

            TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId, 1000f), olderGame);
            TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId, 3000f), newestGame);
            TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId, 2000f), previousGame);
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
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), GameVersionDbId), "The shape of the deleted game version must be stored!");
            Assert.IsTrue(TrackShapeStorage.StoreShape(dbFactory, CreateCompleteRecorder(trackDbId), otherGameVersionDbId), "The shape of the other game version must be stored!");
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