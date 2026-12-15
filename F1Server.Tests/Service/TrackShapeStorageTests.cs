using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains tests verifying that learned track shapes are stored by the <see cref="TrackShapeStorage"/>
/// </summary>
[TestClass]
public class TrackShapeStorageTests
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
            isStored = TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);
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

        var recorder = TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength);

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
    /// Verifies that the shape entity of a complete recorder carries the meta data and all points without a database
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TrackShapeStorageCreateShapeCompleteRecorderReturnsShapeWithPoints()
    {
        const long trackDbId = 910011;

        var recorder = TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength);

        var shape = TrackShapeStorage.CreateShape(recorder, GameVersionDbId);

        Assert.IsNotNull(shape, "A complete recorder must yield a shape!");
        Assert.AreEqual(trackDbId, shape.TrackId, "The track must be set!");
        Assert.AreEqual(GameVersionDbId, shape.GameVersionId, "The game version must be set!");
        Assert.AreEqual(TrackLength, shape.TrackLength, "The track length must be set!");
        Assert.AreEqual(TrackShapeBuilder.DefaultPointSpacing, shape.PointSpacing, "The point spacing must be set!");
        Assert.AreEqual(recorder.Builder.SampleCount, shape.SampleCount, "The sample count must be set!");
        Assert.HasCount(TrackLength / 5, shape.Points, "Every point must be part of the shape!");
        Assert.AreEqual(300f, shape.Points.First(point => point.PointIndex == 60).PositionX, 0.5f, "The position of the points must be set!");
    }

    /// <summary>
    /// Verifies that no shape entity is built from a recorder that does not cover the whole track
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TrackShapeStorageCreateShapeIncompleteRecorderReturnsNull()
    {
        var recorder = new TrackShapeRecorder(910012, TrackLength);

        recorder.Builder.AddSample(new TrackShapeSample(10f, 10f, 1f, 0f));

        Assert.IsNull(TrackShapeStorage.CreateShape(recorder, GameVersionDbId), "An incomplete recorder must yield no shape!");
    }

    /// <summary>
    /// Verifies that a shape entity is stored once and that a second entity of the same track and game version is refused
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void TrackShapeStorageStoreShapeEntityExistingShapeReturnsFalse()
    {
        const long trackDbId = 910013;

        var first = TrackShapeStorage.CreateShape(TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);
        var second = TrackShapeStorage.CreateShape(TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);

        Assert.IsNotNull(first, "The first shape entity must be built!");
        Assert.IsNotNull(second, "The second shape entity must be built!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var isFirstStored = TrackShapeStorage.StoreShape(dbFactory, first);
            var isSecondStored = TrackShapeStorage.StoreShape(dbFactory, second);

            Assert.IsTrue(isFirstStored, "The first shape entity must be stored!");
            Assert.IsFalse(isSecondStored, "An existing shape must not be stored a second time!");
            Assert.AreEqual(1, dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery()?.Count(s => s.TrackId == trackDbId), "Only one shape per track and game version must exist!");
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
            var isFirstStored = TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);

            var isSecondStored = TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);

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
            TrackShapeStorage.StoreShape(dbFactory, TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength), GameVersionDbId);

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

    #endregion // Methods
}