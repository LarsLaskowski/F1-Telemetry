using F1Server.Data;
using F1Server.Tests.WebApi.Controllers;
using F1Server.WebApi.Core;
using F1Server.WebApi.Hubs;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the clients of the <see cref="LiveSessionHub"/> subscribe to the live positions per connection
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
    /// Verifies that a subscribing client is registered as subscriber
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task LiveSessionHubSubscribeLivePositionsRegistersSubscriberAsync()
    {
        var subscribers = new LivePositionsSubscribers();

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, new F1ServerApplicationData(), subscribers))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);

                Assert.AreEqual(ConnectionId, subscribers.GetSubscriptions().Single().ConnectionId, "The connection must be registered as subscriber!");
            }
        }
    }

    /// <summary>
    /// Verifies that an unsubscribing client is no longer an active subscriber while its entry is kept
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task LiveSessionHubUnsubscribeLivePositionsKeepsInactiveEntryAsync()
    {
        var subscribers = new LivePositionsSubscribers();

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, new F1ServerApplicationData(), subscribers))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);

                await hub.UnsubscribeLivePositionsAsync().ConfigureAwait(false);

                Assert.IsEmpty(subscribers.GetSubscriptions(), "An unsubscribed connection must not be an active subscriber!");
                Assert.AreEqual(1, subscribers.Count, "The entry of the connection must be kept!");
            }
        }
    }

    /// <summary>
    /// Verifies that a disconnect forgets the connection
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task LiveSessionHubDisconnectRemovesSubscriberAsync()
    {
        var subscribers = new LivePositionsSubscribers();

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, new F1ServerApplicationData(), subscribers))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
                await hub.OnDisconnectedAsync(null).ConfigureAwait(false);

                Assert.AreEqual(0, subscribers.Count, "A disconnected connection must be forgotten!");
            }
        }
    }

    /// <summary>
    /// Verifies that a subscribe on an already aborted connection leaves no entry and sends nothing
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task LiveSessionHubSubscribeLivePositionsOnAbortedConnectionRegistersNothingAsync()
    {
        var subscribers = new LivePositionsSubscribers();
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = new LivePositionsData()
                      };

        using (var aborted = new CancellationTokenSource())
        {
            await aborted.CancelAsync().ConfigureAwait(false);

            using (var hubContext = new RecordingHubContext())
            {
                using (var hub = CreateHub(hubContext, appData, subscribers))
                {
                    hub.Context = new TestHubCallerContext(ConnectionId, aborted.Token);

                    await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);

                    Assert.AreEqual(0, subscribers.Count, "A subscribe on an aborted connection must leave no entry!");
                    Assert.AreEqual(0, hubContext.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Nothing must be sent to an aborted connection!");
                }
            }
        }
    }

    /// <summary>
    /// Verifies that a subscribing client receives the current snapshot once, addressed to the caller only
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task LiveSessionHubSubscribeLivePositionsWithSnapshotSendsSnapshotToCallerAsync()
    {
        var snapshot = new LivePositionsData();
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = snapshot
                      };

        var subscribers = new LivePositionsSubscribers();

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, appData, subscribers))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            var arguments = hubContext.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

            Assert.AreEqual(1, subscribers.Count, "The client must be registered as subscriber!");
            Assert.HasCount(1, arguments, "The snapshot must be sent exactly once!");
            Assert.HasCount(1, arguments[0], "The message must carry the snapshot as its only argument!");
            Assert.AreSame(snapshot, arguments[0][0], "The message must carry the current snapshot instance!");
            Assert.AreSequenceEqual(["caller"], hubContext.GetRecipients(LivePositionsBroadcaster.LivePositionsMethod).ToList(), "The snapshot must be addressed to the caller only!");
        }
    }

    /// <summary>
    /// Verifies that a subscribing client subscribes but receives nothing while there is no snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task LiveSessionHubSubscribeLivePositionsWithoutSnapshotSendsNothingAsync()
    {
        var subscribers = new LivePositionsSubscribers();

        using (var hubContext = new RecordingHubContext())
        {
            using (var hub = CreateHub(hubContext, new F1ServerApplicationData(), subscribers))
            {
                await hub.SubscribeLivePositionsAsync().ConfigureAwait(false);
            }

            Assert.AreEqual(1, subscribers.Count, "The client must be registered as subscriber!");
            Assert.IsEmpty(hubContext.GetArguments(LivePositionsBroadcaster.LivePositionsMethod), "Nothing must be sent without a snapshot!");
        }
    }

    /// <summary>
    /// Creates a hub whose clients are the given recording context
    /// </summary>
    /// <param name="hubContext">Recording hub context</param>
    /// <param name="appData">Application data holding the snapshot</param>
    /// <param name="subscribers">Registry of the subscribed connections</param>
    /// <returns>The hub</returns>
    private static LiveSessionHub CreateHub(RecordingHubContext hubContext, F1ServerApplicationData appData, LivePositionsSubscribers subscribers)
    {
        return new LiveSessionHub(appData, subscribers)
               {
                   Context = new TestHubCallerContext(ConnectionId),
                   Clients = hubContext
               };
    }

    #endregion // Methods
}