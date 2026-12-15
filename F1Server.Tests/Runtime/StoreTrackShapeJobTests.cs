using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;
using F1Server.Service.Runtime;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Tests for the database writer job storing a learned track shape
/// </summary>
[TestClass]
public class StoreTrackShapeJobTests
{
    #region Constants

    /// <summary>
    /// Length of the synthetic track in meters
    /// </summary>
    private const int TrackLength = 600;

    /// <summary>
    /// Database id of the game version used by the tests
    /// </summary>
    private const long GameVersionDbId = 950001;

    /// <summary>
    /// Event name of the log record of a stored shape
    /// </summary>
    private const string StoredEventName = "TrackShapeStored";

    /// <summary>
    /// Event name of the log record of a shape that was not stored
    /// </summary>
    private const string NotStoredEventName = "TrackShapeNotStored";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates the shape entity of a complete synthetic recorder
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <param name="startX">Position of the first point, so shapes of the same track can be told apart</param>
    /// <returns>Shape entity</returns>
    private static TrackShapeEntity CreateShape(long trackDbId, float startX)
    {
        var shape = TrackShapeStorage.CreateShape(TrackShapeTestData.CreateCompleteRecorder(trackDbId, TrackLength, startX), GameVersionDbId);

        Assert.IsNotNull(shape, "The complete recorder must yield a shape entity!");

        return shape;
    }

    /// <summary>
    /// Counts the shapes of a track for the game version of the tests
    /// </summary>
    /// <param name="trackDbId">Database id of the track</param>
    /// <returns>Number of stored shapes</returns>
    private static int CountShapes(long trackDbId)
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            return dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery()?.Count(s => s.TrackId == trackDbId && s.GameVersionId == GameVersionDbId) ?? -1;
        }
    }

    /// <summary>
    /// Counts the log records of an event
    /// </summary>
    /// <param name="logger">Recording logger</param>
    /// <param name="eventName">Event name</param>
    /// <returns>Number of records of the event</returns>
    private static int CountEvents(RecordingLogger logger, string eventName)
    {
        return logger.EventNames.Count(name => name == eventName);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the job stores the captured shape with its meta data and all points, and logs the track and the
    /// sample count
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task StoreTrackShapeJobExecuteNewShapeStoresShapeAndLogsStoredAsync()
    {
        const long trackDbId = 950101;

        var logger = new RecordingLogger();
        var shape = CreateShape(trackDbId, 0f);

        await new StoreTrackShapeJob(shape, logger).ExecuteAsync().ConfigureAwait(false);

        var points = await new TrackService().GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsNotNull(points, "The shape must be stored by the job!");
        Assert.HasCount(TrackLength / 5, points, "All points of the shape must be stored!");
        Assert.AreEqual(1, CountShapes(trackDbId), "Exactly one shape must be stored!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var stored = dbFactory.GetRepository<TrackShapeRepository>()?.GetQuery()?.First(s => s.TrackId == trackDbId && s.GameVersionId == GameVersionDbId);

            Assert.AreEqual(TrackLength, stored?.TrackLength, "The track length must be stored!");
            Assert.AreEqual(TrackShapeBuilder.DefaultPointSpacing, stored?.PointSpacing, "The point spacing must be stored!");
            Assert.AreEqual(shape.SampleCount, stored?.SampleCount, "The sample count must be stored!");
        }

        Assert.AreEqual(1, CountEvents(logger, StoredEventName), "The stored shape must be logged once!");
        Assert.AreEqual(0, CountEvents(logger, NotStoredEventName), "No not-stored record must be logged!");

        await new TrackService().DeleteTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that a job without a logger stores the shape and reports a second run as not stored without an
    /// exception
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task StoreTrackShapeJobExecuteWithoutLoggerStoresShapeOnceAsync()
    {
        const long trackDbId = 950104;

        await new StoreTrackShapeJob(CreateShape(trackDbId, 0f), null).ExecuteAsync().ConfigureAwait(false);
        await new StoreTrackShapeJob(CreateShape(trackDbId, 100f), null).ExecuteAsync().ConfigureAwait(false);

        Assert.AreEqual(1, CountShapes(trackDbId), "Exactly one shape must be stored without a logger!");

        await new TrackService().DeleteTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that the job stores nothing and leaves the existing shape unchanged when a shape exists, and logs it
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task StoreTrackShapeJobExecuteExistingShapeStoresNothingAndLogsNotStoredAsync()
    {
        const long trackDbId = 950102;

        TrackShapeTestData.StoreTestShape(trackDbId, GameVersionDbId);

        var logger = new RecordingLogger();
        var trackService = new TrackService();
        var pointsBefore = await trackService.GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        await new StoreTrackShapeJob(CreateShape(trackDbId, 100f), logger).ExecuteAsync().ConfigureAwait(false);

        var pointsAfter = await trackService.GetTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);

        Assert.IsNotNull(pointsBefore, "The existing shape must be found!");
        Assert.IsNotNull(pointsAfter, "The existing shape must still exist!");
        Assert.AreEqual(1, CountShapes(trackDbId), "No second shape must be stored!");
        Assert.HasCount(pointsBefore.Count, pointsAfter, "The existing shape must keep its points!");
        Assert.AreEqual(pointsBefore[1].PositionX, pointsAfter[1].PositionX, 0.001f, "The existing shape must stay unchanged!");
        Assert.AreEqual(1, CountEvents(logger, NotStoredEventName), "The refused shape must be logged once!");
        Assert.AreEqual(0, CountEvents(logger, StoredEventName), "No stored record must be logged!");

        await trackService.DeleteTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);
    }

    /// <summary>
    /// Verifies that two jobs of the same track and game version, run one after the other by the database writer,
    /// store exactly one shape, and that the second one is reported as not stored without an exception
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC3")]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task StoreTrackShapeJobExecuteTwoJobsSameTrackStoresOneShapeAsync()
    {
        const long trackDbId = 950103;

        var logger = new RecordingLogger();

        DatabaseWriter.Enqueue(new StoreTrackShapeJob(CreateShape(trackDbId, 0f), logger));
        DatabaseWriter.Enqueue(new StoreTrackShapeJob(CreateShape(trackDbId, 100f), logger));

        await DatabaseWriter.FlushAsync().ConfigureAwait(false);

        Assert.AreEqual(1, CountShapes(trackDbId), "Exactly one shape per track and game version must be stored!");
        Assert.AreEqual(1, CountEvents(logger, StoredEventName), "The first job must log the stored shape!");
        Assert.AreEqual(1, CountEvents(logger, NotStoredEventName), "The second job must log the shape as not stored!");

        await new TrackService().DeleteTrackShapeAsync(trackDbId, GameVersionDbId).ConfigureAwait(false);
    }

    #endregion // Methods
}