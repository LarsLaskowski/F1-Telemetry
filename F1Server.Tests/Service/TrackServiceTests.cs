using F1Server.Data.ViewData;
using F1Server.Service.Tracks;
using F1Server.Tests.Data;
using F1Server.Tests.WebApi.Controllers;

namespace F1Server.Tests.Service;

/// <summary>
/// Contains unit tests verifying the track list of the <see cref="TrackService"/>
/// </summary>
[TestClass]
public class TrackServiceTests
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
        var gameVersionId = ControllerTestData.AddGameVersion(2024);

        TrackShapeTestData.StoreTestShape(trackId, gameVersionId);

        var entry = await GetTrackEntryAsync(trackId).ConfigureAwait(false);

        Assert.IsTrue(entry.HasShape, "A track with a stored shape should be flagged!");
    }

    #endregion // Methods
}