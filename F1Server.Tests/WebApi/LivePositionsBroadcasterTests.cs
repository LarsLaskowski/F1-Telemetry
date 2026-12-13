using F1Server.Data;
using F1Server.Tests.Data;
using F1Server.Tests.WebApi.Controllers;
using F1Server.WebApi.Core;

using Microsoft.Extensions.Logging.Abstractions;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Contains unit tests verifying that the <see cref="LivePositionsBroadcaster"/> sends every snapshot of the live positions
/// once to each subscribed connection, and that a stalled connection delays no other one
/// </summary>
[TestClass]
public class LivePositionsBroadcasterTests
{
    #region Constants

    /// <summary>
    /// Maximum time in milliseconds a test waits for a broadcast of the background service
    /// </summary>
    private const int BroadcastTimeout = 10000;

    /// <summary>
    /// Connection id of the first test subscriber
    /// </summary>
    private const string ConnectionA = "connection-a";

    /// <summary>
    /// Connection id of the second test subscriber
    /// </summary>
    private const string ConnectionB = "connection-b";

    /// <summary>
    /// Recipient of the messages to the first test subscriber
    /// </summary>
    private const string RecipientA = "client:" + ConnectionA;

    /// <summary>
    /// Recipient of the messages to the second test subscriber
    /// </summary>
    private const string RecipientB = "client:" + ConnectionB;

    /// <summary>
    /// Event name of the log record of a skipped snapshot
    /// </summary>
    private const string SkippedEvent = "LivePositionsSnapshotSkipped";

    /// <summary>
    /// Event name of the log record of a failed send
    /// </summary>
    private const string FailedEvent = "LivePositionsBroadcastFailed";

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

    /// <summary>
    /// Creates a registry holding the given subscribers
    /// </summary>
    /// <param name="connectionIds">Connection ids of the subscribers</param>
    /// <returns>Registry</returns>
    private static LivePositionsSubscribers CreateSubscribers(params string[] connectionIds)
    {
        var subscribers = new LivePositionsSubscribers();

        foreach (var connectionId in connectionIds)
        {
            subscribers.Subscribe(connectionId);
        }

        return subscribers;
    }

    /// <summary>
    /// Counts the log records of an event
    /// </summary>
    /// <param name="logger">Recording logger</param>
    /// <param name="eventName">Event name</param>
    /// <returns>Number of records</returns>
    private static int CountEvents(TypedRecordingLogger<LivePositionsBroadcaster> logger, string eventName)
    {
        return logger.EventNames.Count(name => name == eventName);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that a new snapshot is sent once to the subscribed connection
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void LivePositionsBroadcasterBroadcastNewSnapshotSendsOnce()
    {
        var snapshot = CreateSnapshot(1);
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = snapshot
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isFirstSent = broadcaster.Broadcast(CancellationToken.None);
                var isSecondSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsTrue(isFirstSent, "A new snapshot must be sent!");
                Assert.IsFalse(isSecondSent, "A snapshot must not be sent a second time!");
                Assert.AreEqual(1, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "The snapshot must be sent exactly once!");
                Assert.AreSequenceEqual([RecipientA], hub.GetRecipients(LivePositionsBroadcaster.LivePositionsMethod).ToList(), "The snapshot must only be sent to the subscribed connection!");
                Assert.AreSame(snapshot, hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod)[0][0], "The snapshot must be sent unchanged!");
            }
        }
    }

    /// <summary>
    /// Verifies that every replaced snapshot is sent
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void LivePositionsBroadcasterBroadcastReplacedSnapshotSendsAgain()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = CreateSnapshot(2);

                var isSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsTrue(isSent, "A replaced snapshot must be sent!");
                Assert.AreEqual(2, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Every snapshot must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that nothing is sent without a live session
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void LivePositionsBroadcasterBroadcastWithoutSnapshotSendsNothing()
    {
        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(new F1ServerApplicationData(), CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsFalse(isSent, "Without snapshot nothing must be sent!");
                Assert.AreEqual(0, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Without snapshot no message must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that nothing is sent without subscribers
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void LivePositionsBroadcasterBroadcastWithoutSubscribersSendsNothing()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsFalse(isSent, "Without subscribers nothing must be sent!");
                Assert.AreEqual(0, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "Without subscribers no message must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that a cleared snapshot is sent once as null to the subscribed connection
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void LivePositionsBroadcasterBroadcastClearedSnapshotSendsNullOnce()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = null;

                var isClearSent = broadcaster.Broadcast(CancellationToken.None);
                var isRepeatSent = broadcaster.Broadcast(CancellationToken.None);
                var messages = hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

                Assert.IsTrue(isClearSent, "A cleared snapshot must be sent!");
                Assert.IsFalse(isRepeatSent, "A cleared snapshot must not be sent a second time!");
                Assert.HasCount(2, messages, "The snapshot and its clearing must each be sent exactly once!");
                Assert.IsNull(messages[1][0], "The cleared snapshot must be sent as null!");
                Assert.AreSequenceEqual([RecipientA, RecipientA], hub.GetRecipients(LivePositionsBroadcaster.LivePositionsMethod).ToList(), "The cleared snapshot must only be sent to the subscribed connection!");
            }
        }
    }

    /// <summary>
    /// Verifies that the started background service sends a published snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task LivePositionsBroadcasterStartSendsPublishedSnapshotAsync()
    {
        var appData = new F1ServerApplicationData();

        using (var hub = new RecordingHubContext())
        {
            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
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

    /// <summary>
    /// Verifies that a subscriber whose send never completes does not delay the others
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void LivePositionsBroadcasterBroadcastWithStalledSubscriberSendsToOthers()
    {
        var first = CreateSnapshot(1);
        var second = CreateSnapshot(2);
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = first
                      };
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA, ConnectionB), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                var isFirstSent = broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = second;

                var isSecondSent = broadcaster.Broadcast(CancellationToken.None);
                var messagesB = hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod, RecipientB);

                Assert.IsTrue(isFirstSent, "The first snapshot must be sent!");
                Assert.IsTrue(isSecondSent, "The second snapshot must be sent to the healthy subscriber!");
                Assert.HasCount(2, messagesB, "The healthy subscriber must receive every snapshot!");
                Assert.AreSame(first, messagesB[0][0], "The healthy subscriber must receive the first snapshot unchanged!");
                Assert.AreSame(second, messagesB[1][0], "The healthy subscriber must receive the second snapshot unchanged!");
            }
        }
    }

    /// <summary>
    /// Verifies that new snapshots are skipped, not queued, while the previous send to a subscriber is pending
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void LivePositionsBroadcasterBroadcastWithPendingSendSkipsSnapshot()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var logger = new TypedRecordingLogger<LivePositionsBroadcaster>();
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, logger))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = CreateSnapshot(2);

                var isSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsFalse(isSent, "No send must be started while the previous one is pending!");
                Assert.AreEqual(1, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "At most one send per subscriber may be pending!");
                Assert.AreEqual(1, CountEvents(logger, SkippedEvent), "The skip must be logged once per tick!");
            }
        }
    }

    /// <summary>
    /// Verifies that the skips of several stalled subscribers are logged once per tick with the number of skipped subscribers
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void LivePositionsBroadcasterBroadcastWithTwoStalledSubscribersLogsOncePerTickWithCount()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var logger = new TypedRecordingLogger<LivePositionsBroadcaster>();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, new TaskCompletionSource().Task);
            hub.SetSendResult(ConnectionB, new TaskCompletionSource().Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA, ConnectionB), hub, logger))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = CreateSnapshot(2);
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = CreateSnapshot(3);
                broadcaster.Broadcast(CancellationToken.None);

                var skipped = logger.Records.Where(record => record.EventName == SkippedEvent).ToList();

                Assert.HasCount(2, skipped, "Exactly one skip record per tick must be written!");
                Assert.IsTrue(skipped.All(record => record.State.Any(pair => pair.Key == "SkippedCount" && Equals(pair.Value, 2))), "Each record must state both skipped subscribers!");
            }
        }
    }

    /// <summary>
    /// Verifies that after the pending send completed only the current snapshot is sent
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void LivePositionsBroadcasterBroadcastAfterPendingSendSendsLatestSnapshot()
    {
        var latest = CreateSnapshot(3);
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = CreateSnapshot(2);
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = latest;
                broadcaster.Broadcast(CancellationToken.None);

                stalled.SetResult();

                var isSent = broadcaster.Broadcast(CancellationToken.None);
                var messages = hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

                Assert.IsTrue(isSent, "The current snapshot must be sent once the pending send completed!");
                Assert.HasCount(2, messages, "The skipped snapshots must not be sent later!");
                Assert.AreSame(latest, messages[1][0], "Only the current snapshot must be sent!");
            }
        }
    }

    /// <summary>
    /// Verifies that a snapshot cleared during a pending send is sent once as null afterwards
    /// </summary>
    [TestMethod]
    [TestCategory("AC2")]
    public void LivePositionsBroadcasterBroadcastClearedDuringPendingSendSendsNullOnce()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                broadcaster.Broadcast(CancellationToken.None);

                appData.LivePositions = null;
                broadcaster.Broadcast(CancellationToken.None);

                stalled.SetResult();

                var isClearSent = broadcaster.Broadcast(CancellationToken.None);
                var isRepeatSent = broadcaster.Broadcast(CancellationToken.None);
                var messages = hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod);

                Assert.IsTrue(isClearSent, "The clearing must be sent once the pending send completed!");
                Assert.IsFalse(isRepeatSent, "The clearing must not be sent a second time!");
                Assert.HasCount(2, messages, "The snapshot and its clearing must each be sent exactly once!");
                Assert.IsNull(messages[1][0], "The clearing must be sent as null!");
            }
        }
    }

    /// <summary>
    /// Verifies that a faulted send is logged once and the subscriber gets the next snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task LivePositionsBroadcasterBroadcastFaultedSendLogsFailureOnceAsync()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var logger = new TypedRecordingLogger<LivePositionsBroadcaster>();
        var subscribers = CreateSubscribers(ConnectionA);

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, Task.FromException(new InvalidOperationException("Send failed")));

            using (var broadcaster = new LivePositionsBroadcaster(appData, subscribers, hub, logger))
            {
                broadcaster.Broadcast(CancellationToken.None);

                await subscribers.GetSubscriptions()[0].PendingSend.ConfigureAwait(false);

                Assert.AreEqual(1, CountEvents(logger, FailedEvent), "A faulted send must be logged exactly once!");

                appData.LivePositions = CreateSnapshot(2);

                var isSent = broadcaster.Broadcast(CancellationToken.None);

                await subscribers.GetSubscriptions()[0].PendingSend.ConfigureAwait(false);

                Assert.IsTrue(isSent, "The subscriber must get the next snapshot after a failed send!");
                Assert.AreEqual(2, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "The next snapshot must be sent as usual!");
                Assert.AreEqual(2, CountEvents(logger, FailedEvent), "Each faulted send must be logged exactly once!");
            }
        }
    }

    /// <summary>
    /// Verifies that a cancelled send is not logged
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC3")]
    public async Task LivePositionsBroadcasterBroadcastCanceledSendLogsNothingAsync()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var logger = new TypedRecordingLogger<LivePositionsBroadcaster>();
        var subscribers = CreateSubscribers(ConnectionA);

        using (var cancellation = new CancellationTokenSource())
        {
            await cancellation.CancelAsync().ConfigureAwait(false);

            using (var hub = new RecordingHubContext())
            {
                hub.SetSendResult(ConnectionA, Task.FromCanceled(cancellation.Token));

                using (var broadcaster = new LivePositionsBroadcaster(appData, subscribers, hub, logger))
                {
                    broadcaster.Broadcast(cancellation.Token);

                    await subscribers.GetSubscriptions()[0].PendingSend.ConfigureAwait(false);

                    Assert.AreEqual(0, CountEvents(logger, FailedEvent), "A cancelled send must not be logged!");
                }
            }
        }
    }

    /// <summary>
    /// Verifies that the background loop keeps sending to healthy subscribers while one is stalled and ends on stop
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC4")]
    public async Task LivePositionsBroadcasterStartWithStalledSubscriberKeepsSendingAsync()
    {
        var second = CreateSnapshot(2);
        var appData = new F1ServerApplicationData();
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA, ConnectionB), hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                await broadcaster.StartAsync(CancellationToken.None).ConfigureAwait(false);

                appData.LivePositions = CreateSnapshot(1);
                hub.WaitForMessages(LivePositionsBroadcaster.LivePositionsMethod, RecipientB, 1, BroadcastTimeout);

                appData.LivePositions = second;

                var messagesB = hub.WaitForMessages(LivePositionsBroadcaster.LivePositionsMethod, RecipientB, 2, BroadcastTimeout);

                using (var stopCancellation = new CancellationTokenSource(BroadcastTimeout))
                {
                    await broadcaster.StopAsync(stopCancellation.Token).ConfigureAwait(false);
                }

                Assert.HasCount(2, messagesB, "The healthy subscriber must keep receiving snapshots!");
                Assert.AreSame(second, messagesB[1][0], "The healthy subscriber must receive the second snapshot!");
                Assert.HasCount(1, hub.GetArguments(LivePositionsBroadcaster.LivePositionsMethod, RecipientA), "The stalled subscriber must have only one send pending!");
                Assert.IsNotNull(broadcaster.ExecuteTask, "The background loop must have been started!");
                Assert.IsTrue(broadcaster.ExecuteTask.IsCompleted, "Stopping must end the background loop!");
            }
        }
    }

    /// <summary>
    /// Verifies that the started background loop survives a faulted send, logs it once and sends the next snapshot
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test</returns>
    [TestMethod]
    [TestCategory("AC7")]
    public async Task LivePositionsBroadcasterStartFaultedSendKeepsSendingAsync()
    {
        var second = CreateSnapshot(2);
        var appData = new F1ServerApplicationData();
        var logger = new TypedRecordingLogger<LivePositionsBroadcaster>();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, Task.FromException(new InvalidOperationException("Send failed")));

            using (var broadcaster = new LivePositionsBroadcaster(appData, CreateSubscribers(ConnectionA), hub, logger))
            {
                await broadcaster.StartAsync(CancellationToken.None).ConfigureAwait(false);

                appData.LivePositions = CreateSnapshot(1);
                hub.WaitForMessages(LivePositionsBroadcaster.LivePositionsMethod, RecipientA, 1, BroadcastTimeout);

                hub.SetSendResult(ConnectionA, Task.CompletedTask);
                appData.LivePositions = second;

                var messages = hub.WaitForMessages(LivePositionsBroadcaster.LivePositionsMethod, RecipientA, 2, BroadcastTimeout);

                Assert.IsNotNull(broadcaster.ExecuteTask, "The background loop must have been started!");

                var isLoopRunning = broadcaster.ExecuteTask.IsCompleted == false;

                using (var stopCancellation = new CancellationTokenSource(BroadcastTimeout))
                {
                    await broadcaster.StopAsync(stopCancellation.Token).ConfigureAwait(false);
                }

                Assert.HasCount(2, messages, "The subscriber must get the next snapshot after the faulted send!");
                Assert.AreSame(second, messages[1][0], "The next snapshot must be the one sent after the faulted send!");
                Assert.AreEqual(1, CountEvents(logger, FailedEvent), "The faulted send must be logged exactly once!");
                Assert.IsTrue(isLoopRunning, "A faulted send must not end the background loop!");
            }
        }
    }

    /// <summary>
    /// Verifies that unsubscribing and subscribing again does not start a second send to a stalled connection
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void LivePositionsBroadcasterBroadcastResubscribedWithPendingSendStartsNoSecondSend()
    {
        var appData = new F1ServerApplicationData
                      {
                          LivePositions = CreateSnapshot(1)
                      };
        var subscribers = CreateSubscribers(ConnectionA);
        var stalled = new TaskCompletionSource();

        using (var hub = new RecordingHubContext())
        {
            hub.SetSendResult(ConnectionA, stalled.Task);

            using (var broadcaster = new LivePositionsBroadcaster(appData, subscribers, hub, NullLogger<LivePositionsBroadcaster>.Instance))
            {
                broadcaster.Broadcast(CancellationToken.None);

                subscribers.Unsubscribe(ConnectionA);
                subscribers.Subscribe(ConnectionA);
                appData.LivePositions = CreateSnapshot(2);

                var isSent = broadcaster.Broadcast(CancellationToken.None);

                Assert.IsFalse(isSent, "A re-subscribed stalled connection must not get a second send!");
                Assert.AreEqual(1, hub.CountMessages(LivePositionsBroadcaster.LivePositionsMethod), "At most one send per connection may be pending!");
            }
        }
    }

    #endregion // Methods
}