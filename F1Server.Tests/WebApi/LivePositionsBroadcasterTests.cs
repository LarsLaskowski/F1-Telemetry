using F1Server.Data;
using F1Server.Tests.WebApi.Controllers;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the <see cref="LivePositionsBroadcaster"/> sends every snapshot of the live positions
/// once to the subscribed clients
/// </summary>
[TestClass]
public class LivePositionsBroadcasterTests
{
    #region Constants

    /// <summary>
    /// Maximum time in milliseconds a test waits for a broadcast of the background service
    /// </summary>
    private const int BroadcastTimeout = 10000;

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates a snapshot with one car
    /// </summary>
    /// <param name="frameIdentifier">Frame identifier of the snapshot</param>
    /// <returns>Snapshot</returns>
    private static LivePositionsData CreateSnapshot(uint frameIdentifier)
    {
        return new LivePositionsData
               {
                   SessionDbId = 480100,
                   FrameIdentifier = frameIdentifier,
                   Cars = [
                              new LiveCarPositionData
                              {
                                  DriverName = "Test Driver",
                                  TeamName = "Test Team"
                              }
                          ]
               };
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a new snapshot is sent once to the group of the subscribed clients
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LivePositionsBroadcasterBroadcastNewSnapshotSendsOnceAsync()
    {
        var snapshot = CreateSnapshot(1);
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = snapshot
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isFirstSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);
                var isSecondSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);

                Assert.IsTrue(isFirstSent, "A new snapshot must be sent!");
                Assert.IsFalse(isSecondSent, "A snapshot must not be sent a second time!");
                Assert.AreEqual(1, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "The snapshot must be sent exactly once!");
                Assert.AreEqual(LiveSessionHub.LivePositionsGroup, hub.LastGroupName, "The snapshot must only be sent to the subscribed clients!");
                Assert.AreSame(snapshot, hub.WaitForMessage(LivePositionsBroadcaster.LivePositionsMethod, BroadcastTimeout)?[0], "The snapshot must be sent unchanged!");
            }
        }
    }

    /// <summary>
    /// Verifies that every replaced snapshot is sent
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LivePositionsBroadcasterBroadcastReplacedSnapshotSendsAgainAsync()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);

                appData.LivePositions = CreateSnapshot(2);

                var isSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);

                Assert.IsTrue(isSent, "A replaced snapshot must be sent!");
                Assert.AreEqual(2, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Every snapshot must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that nothing is sent without a live session
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LivePositionsBroadcasterBroadcastWithoutSnapshotSendsNothingAsync()
    {
        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(new F1ServerApplicationData(), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);

                Assert.IsFalse(isSent, "Without snapshot nothing must be sent!");
                Assert.AreEqual(0, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Without snapshot no message must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that a cleared snapshot is sent once as null to the group of the subscribed clients
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC7")]
    public async Task LivePositionsBroadcasterBroadcastClearedSnapshotSendsNullOnceAsync()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);

                appData.LivePositions = null;

                var isClearSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);
                var isRepeatSent = await broadcaster.BroadcastAsync(CancellationToken.None).ConfigureAwait(false);
                var messages = hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

                Assert.IsTrue(isClearSent, "A cleared snapshot must be sent!");
                Assert.IsFalse(isRepeatSent, "A cleared snapshot must not be sent a second time!");
                Assert.HasCount(2, messages, "The snapshot and its clearing must each be sent exactly once!");
                Assert.IsNull(messages[1][0], "The cleared snapshot must be sent as null!");
                Assert.AreEqual(LiveSessionHub.LivePositionsGroup, hub.LastGroupName, "The cleared snapshot must only be sent to the subscribed clients!");
            }
        }
    }

    /// <summary>
    /// Verifies that the started background service sends a published snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LivePositionsBroadcasterStartSendsPublishedSnapshotAsync()
    {
        var appData = new F1ServerApplicationData();

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                await broadcaster.StartAsync(CancellationToken.None).ConfigureAwait(false);

                appData.LivePositions = CreateSnapshot(3);

                var arguments = hub.WaitForMessage(LivePositionsBroadcaster.LivePositionsMethod, BroadcastTimeout);

                await broadcaster.StopAsync(CancellationToken.None).ConfigureAwait(false);

                Assert.IsNotNull(arguments, "The background service must send the published snapshot!");
                Assert.AreSame(appData.LivePositions, arguments[0], "The published snapshot must be sent!");
            }
        }
    }

    #endregion // Methods
}