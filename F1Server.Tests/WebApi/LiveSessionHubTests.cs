using F1Server.Data;
using F1Server.Tests.WebApi.Controllers;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

using Microsoft.AspNetCore.SignalR;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the clients of the <see cref="LiveSessionHub"/> subscribe to the live positions
/// </summary>
[TestClass]
public class LiveSessionHubTests
{
    #region Constants

    /// <summary>
    /// Connection id of the test client
    /// </summary>
    private const string ConnectionId = "test-connection";

    #endregion // Constants

    #region Methods

    /// <summary>
    /// Verifies that a subscribing client is added to the group of the live positions and removed when unsubscribing
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    public async Task LiveSessionHubSubscribeLivePositionsAddsClientToGroupAsync()
    {
        List<(string ConnectionId, string GroupName, bool IsAdded)> expectedChanges = [
                                                                                          (ConnectionId, LiveSessionHub.LivePositionsGroup, true),
                                                                                          (ConnectionId, LiveSessionHub.LivePositionsGroup, false)
                                                                                      ];

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = new LiveSessionHub(new F1ServerApplicationData()))
            {
                hub.Context = new TestHubCallerContext(ConnectionId);
                hub.Groups = ((IHubContext<LiveSessionHub>)hubContext).Groups;

                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
                await hub.UnsubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            Assert.AreSequenceEqual(expectedChanges, hubContext.GroupChanges.ToList(), "The client must be added to the group of the live positions and removed again!");
        }
    }

    /// <summary>
    /// Verifies that a subscribing client receives the current snapshot once, addressed to the caller only
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC1")]
    public async Task LiveSessionHubSubscribeLivePositionsWithSnapshotSendsSnapshotToCallerAsync()
    {
        var snapshot = new LivePositionsData();
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = snapshot
                      };

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, appData))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            var arguments = hubContext.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

            Assert.AreSequenceEqual([(ConnectionId, LiveSessionHub.LivePositionsGroup, true)], hubContext.GroupChanges.ToList(), "The client must be added to the group of the live positions!");
            Assert.HasCount(1, arguments, "The snapshot must be sent exactly once!");
            Assert.HasCount(1, arguments[0], "The message must carry the snapshot as its only argument!");
            Assert.AreSame(snapshot, arguments[0][0], "The message must carry the current snapshot instance!");
            Assert.AreSequenceEqual(["caller"], hubContext.GetRecipients(LivePositionsBroadcaster.LivePositionsMethod).ToList(), "The snapshot must be addressed to the caller only!");
        }
    }

    /// <summary>
    /// Verifies that a subscribing client joins the group but receives nothing while there is no snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC2")]
    public async Task LiveSessionHubSubscribeLivePositionsWithoutSnapshotSendsNothingAsync()
    {
        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, new F1ServerApplicationData()))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            Assert.AreSequenceEqual([(ConnectionId, LiveSessionHub.LivePositionsGroup, true)], hubContext.GroupChanges.ToList(), "The client must be added to the group of the live positions!");
            Assert.IsEmpty(hubContext.GetArguments(LivePositionsBroadcaster.LivePositionsMethod), "Nothing must be sent without a snapshot!");
        }
    }

    /// <summary>
    /// Creates a hub whose group manager and clients are the given recording context
    /// </summary>
    /// <param name="hubContext">Recording hub context</param>
    /// <param name="appData">Application data holding the snapshot</param>
    /// <returns>The hub</returns>
    private static LiveSessionHub CreateHub(RecordingHubContext hubContext, F1ServerApplicationData appData)
    {
        return new LiveSessionHub(appData)
               {
                   Context = new TestHubCallerContext(ConnectionId),
                   Groups = ((IHubContext<LiveSessionHub>)hubContext).Groups,
                   Clients = hubContext
               };
    }

    #endregion // Methods
}