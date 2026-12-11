# Plan: Live positions are sent per connection, so a stalled subscriber delays only itself

Source: Issue #696
Tier: standard — changes how live positions are broadcast (behavior), creates, changes or removes no security control.
Security areas touched: Anonymous Web API and `/live` hub (`LiveSessionHub` gains a disconnect handler and a
per-connection registry; an anonymous client must not be able to make the server hold unbounded pending work)

## Problem / root cause

`F1Server.WebApi/Core/LivePositionsBroadcaster.cs:89-91` awaits the group send inside the timer loop (lines 108-116).
A group send stays pending while any one connection does not drain (fact 1), so no subscriber receives snapshots
until SignalR aborts the stalled connection. The Product Manager chose per-connection sends (log, escalation answer).

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | A group send writes to every member synchronously and returns `Task.WhenAll` over the writes that did not complete synchronously | aspnetcore `main`, `DefaultHubLifetimeManager.SendGroupAsync` / `SendToGroupConnections` (read) | confirmed |
| 2 | A per-connection send (`Clients.Client(id)`) returns that connection's write task only; an unknown id returns a completed task | same file, `SendConnectionAsync` (`connection.WriteAsync(...).AsTask()`, `connection == null` → `Task.CompletedTask`) | confirmed |
| 3 | A connection holds its write lock until its flush completes; later writes wait in `WriteSlowAsync`, so sending to a stalled connection every tick queues one waiter per tick | `HubConnectionContext.WriteAsync` / `CompleteWriteAsync` / `WriteSlowAsync` (read) | confirmed |
| 4 | SignalR catches write failures and aborts the connection instead of faulting the send task, so `LivePositionsBroadcastFailed` fires only for other faults | `CompleteWriteAsync`, `WriteCore` catch blocks (read) | confirmed |
| 5 | Hub invocations of one connection run one at a time (default `MaximumParallelInvocationsPerClient` = 1), so the hub's awaited caller send on subscribe cannot pile up for one connection | ASP.NET Core `HubOptions` default; `LiveSessionHub.cs:60` awaits the send | confirmed |
| 6 | No `AppMetrics` instrument fits skipped snapshots | `F1Server.Observability/AppMetrics.cs:55-90`: packet, DB and processing instruments only | confirmed |
| 7 | `LiveSessionHub.LivePositionsGroup` is used only by the hub, the broadcaster and their tests; the web app only calls `SubscribeLivePositions`/`UnsubscribeLivePositions` and re-subscribes after every reconnect | grep; `F1ServerApp/src/app/services/signalr.service.ts:62,72,78-89` | confirmed |
| 8 | `RecordingHubContext.SendCoreAsync` always returns a completed task, and `Client(id)` records the recipient `unrecorded`, which no test asserts | `RecordingHubContext.cs`; grep for `unrecorded` in tests | confirmed |
| 9 | Decisions 0005 and 0023 are unreleased | `git tag --contains` of their adding commits: empty (latest tag v1.19.1) | confirmed |
| 10 | The issue's step 1 ("the broadcaster still attempts to send" a second snapshot while the first send is pending) contradicts its skip rule; per connection, a healthy subscriber gets the second snapshot and the stalled one skips it | issue body | confirmed |
| 11 | `OnDisconnectedAsync` can run while a `SubscribeLivePositions` call of the same connection is still running, because SignalR does not wait for running hub calls. `ConnectionAborted` is cancelled before the disconnect handler runs, so a subscribe that checks it after registering sees the abort whenever its `Subscribe` came after the `Remove` | aspnetcore `main`, read by Security: `HubConnectionHandler.cs` 444-453 (`await connection.AbortAsync()`, `_ = ActiveInvocationLimit.TryAcquire()`, then `OnDisconnectedAsync`); `ChannelBasedSemaphore.RunAsync` (`_ = RunTask(...)`); `HubConnectionContext.cs` 873-898 (token cancelled before `_abortCompletedTcs` is set) | confirmed |

## Acceptance criteria

- AC1: A subscriber whose send never completes does not delay the others: with subscribers A (stalled) and B, each
  new snapshot is sent to B, and `Broadcast` returns at once.
- AC2: While a subscriber's send is pending, new snapshots for it are skipped, not queued: at most one send per
  subscriber is pending. Each tick that skips at least one subscriber logs `LivePositionsSnapshotSkipped` (Debug)
  once, with the number skipped. Once the pending send has completed, the next `Broadcast` sends that subscriber the
  current snapshot only. That is `null` when the snapshot was cleared meanwhile and the subscriber had received a
  snapshot before (decision 0005).
- AC3: A faulted send is logged once with `LivePositionsBroadcastFailed`, and that subscriber gets the next snapshot
  as usual. A cancelled send is not logged.
- AC4: The background loop keeps sending to healthy subscribers while one is stalled, and `StopAsync` ends it
  (`ExecuteTask` completed).
- AC5: Subscriptions are per connection: `SubscribeLivePositions` registers the connection, `UnsubscribeLivePositions`
  stops sends to it, and a disconnect forgets it. A subscribe on a connection that is already aborted leaves no entry (fact 11). A connection keeps its pending send across unsubscribe and
  re-subscribe, so a stalled connection never has two sends pending. No SignalR group is used any more.
- AC6: Unchanged behavior per subscriber: a new snapshot is sent once, nothing is sent without a snapshot or without
  subscribers, a cleared snapshot is sent once as `null`, and a subscribing client gets the current snapshot from the
  hub at once (decision 0023).
- AC7: The class summaries of `LivePositionsBroadcaster` and `LiveSessionHub`, *Live positions* and the
  `LiveSessionHub` bullet of `docs/ARCHITECTURE.md`, and `docs/areas/live-session.md` describe per-connection sending
  and the skip.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `LivePositionsBroadcasterBroadcastWithStalledSubscriberSendsToOthers` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC2 | `LivePositionsBroadcasterBroadcastWithPendingSendSkipsSnapshot`, `LivePositionsBroadcasterBroadcastAfterPendingSendSendsLatestSnapshot`, `LivePositionsBroadcasterBroadcastClearedDuringPendingSendSendsNullOnce`, `LivePositionsBroadcasterBroadcastWithTwoStalledSubscribersLogsOncePerTickWithCount` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC3 | `LivePositionsBroadcasterBroadcastFaultedSendLogsFailureOnce`, `LivePositionsBroadcasterBroadcastCanceledSendLogsNothing` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC4 | `LivePositionsBroadcasterStartWithStalledSubscriberKeepsSendingAsync` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC5 | `LivePositionsSubscribersSubscribeTwiceKeepsOneSubscription`, `LivePositionsSubscribersUnsubscribeExcludesSubscription`, `LivePositionsSubscribersRemoveForgetsConnection`, `LivePositionsBroadcasterBroadcastResubscribedWithPendingSendStartsNoSecondSend`; `LiveSessionHubSubscribeLivePositionsRegistersSubscriberAsync`, `LiveSessionHubDisconnectRemovesSubscriberAsync`, `LiveSessionHubSubscribeLivePositionsOnAbortedConnectionRegistersNothingAsync` | `F1Server.Tests/WebApi/LivePositionsSubscribersTests.cs`, `LivePositionsBroadcasterTests.cs`, `LiveSessionHubTests.cs` |
| AC6 | existing tests adapted: `LivePositionsBroadcasterBroadcastNewSnapshotSendsOnce`, `…ReplacedSnapshotSendsAgain`, `…WithoutSnapshotSendsNothing`, `…ClearedSnapshotSendsNullOnce`, `LivePositionsBroadcasterStartSendsPublishedSnapshotAsync`, new `LivePositionsBroadcasterBroadcastWithoutSubscribersSendsNothing`; `LiveSessionHubSubscribeLivePositionsWithSnapshotSendsSnapshotToCallerAsync`, `…WithoutSnapshotSendsNothingAsync` | `LivePositionsBroadcasterTests.cs`, `LiveSessionHubTests.cs` |
| AC7 | check: Reviewer reads the summaries and both documents against the code (step 8) | — |

The tests call `Broadcast` directly, so they need no timer. AC4 is the only test that runs the real 100 ms timer, as
the existing start test does. It waits until a message addressed to `client:{B}` exists (a recipient-aware wait added to `RecordingHubContext`, or
`GetRecipients` polled against a deadline), since `WaitForMessage` would return A's recorded attempt. After A's first
send is pending, it publishes a second snapshot, asserts that B receives that same reference, and then stops with a
token that cancels after `BroadcastTimeout` and asserts that `ExecuteTask` is completed. The adapted hub test
`…RegistersSubscriberAsync` keeps its unsubscribe step. After `UnsubscribeLivePositionsAsync` it asserts that
`GetSubscriptions()` no longer holds the connection and that `Count` still counts it. The aborted-connection test uses
a `TestHubCallerContext` whose `ConnectionAborted` is already cancelled and asserts that `Count` is 0. The stalled send is a `TaskCompletionSource` task that the test never completes (AC1, AC4)
or completes later (AC2). The adapted existing tests replace their old ids (`AC7` of #693, `AC1`/`AC2` of #695) with
this plan's ids, because the ids belong to this plan from now on.

## Approach

- **Registry** `LivePositionsSubscribers` (singleton, `F1Server.WebApi/Core`, registered in `WebHosting.StartWebHosting`
  beside the broadcaster) holds a `ConcurrentDictionary<string, LivePositionsSubscription>` keyed by connection id.
  - `Subscribe(id)` adds the entry or reactivates the existing one (`IsSubscribed = true`).
  - `Unsubscribe(id)` sets `IsSubscribed = false` and keeps the entry, with its `PendingSend` and `LastSnapshot`, so
    subscribe/unsubscribe loops cannot start a second send to a stalled connection.
  - `Remove(id)` (on disconnect) drops the entry. Its abandoned pending task is completed by SignalR's abort.
  - `GetSubscriptions()` returns a copied list of the active entries.
  - Entries are bounded by the open connections: `Remove` on disconnect, plus the hub's aborted-connection guard.
- **Subscription** `LivePositionsSubscription` holds `ConnectionId`, `IsSubscribed` (`volatile` backing field: the
  hub writes it, the loop reads it, and a stale read costs one tick), `LastSnapshot` and `PendingSend`
  (initially `Task.CompletedTask`). Only `Broadcast` writes `LastSnapshot` and `PendingSend`, and it runs one call
  at a time (the timer loop, or a test).
- **Broadcaster** `Broadcast(cancellationToken)` reads `_appData.LivePositions` once, then for each active
  subscription:
  - skip it when the snapshot is the same reference as its `LastSnapshot`;
  - otherwise, when its `PendingSend` is not completed, count a skip;
  - otherwise set `LastSnapshot` and `PendingSend = SendToConnectionAsync(id, snapshot, token)` and count a send.
  - It logs `LivePositionsSnapshotSkipped(count)` once when the count is above 0, and returns whether at least one
    send was started.

  A new subscription starts with `LastSnapshot` `null`, so it gets nothing while there is no snapshot, and otherwise
  gets the current one with the next tick. That second copy, after the hub's copy, is already allowed by decision
  0023. `SendToConnectionAsync` (private, `async Task`) awaits `_hub.Clients.Client(id).SendAsync(...)` with
  `ConfigureAwait(false)`, swallows an `OperationCanceledException` without logging (the task then completes
  normally) and catches every other exception into `LivePositionsBroadcastFailed`. A synchronous throw from SignalR is therefore logged the same way, once.
  `ExecuteAsync` calls `Broadcast(stoppingToken)` each tick without try/catch (nothing in `Broadcast` throws any
  more) and does not await pending sends on stop.
- **Hub** `LiveSessionHub` takes the registry. `SubscribeLivePositionsAsync` calls `Subscribe(Context.ConnectionId)`.
  If `Context.ConnectionAborted.IsCancellationRequested` is true right after that, it calls `Remove` and returns
  without sending, so a subscribe that races the disconnect leaves no entry (fact 11). The entry bound therefore holds
  even if a hub filter or `[Authorize]` is added later. Otherwise it sends the current snapshot to the caller as today. `UnsubscribeLivePositionsAsync` calls `Unsubscribe` and
  returns `Task.CompletedTask`. The `OnDisconnectedAsync` override calls `Remove` and then the base method. The group
  `LivePositions` and its constant are removed.
- **Resource bound** at most one pending broadcaster send per connection, entries bounded by connections. Its test
  seam is `RecordingHubContext`: the Tester extends it so `Client(id)` records the recipient `client:{id}`, and a new
  `SetSendResult(string connectionId, Task result)` makes sends addressed to that connection return the given task
  (all others complete). `CountMessages` and `GetRecipients` then show one attempt per stalled connection.
- **Log layout** `LivePositionsSnapshotSkipped`: EventId 2, `LogLevel.Debug`, message
  `"Skipped the live positions snapshot for {SkippedCount} subscribers whose previous send is still pending."`.
- Reproduce first: the AC1 and AC4 tests are written in step 5 against the skeleton and fail there. They model the
  stall with a never-completing per-connection send (facts 1 to 3).

Early draft PR: no

## Options considered

Reasons in decision 0024 (*Options considered*):

1. Skip while the group send is pending (the issue's design): every viewer still freezes; rejected by the Product
   Manager.
2. Per-connection sends, one pending send per connection: chosen.
3. Fire-and-forget group sends: unbounded queue on a stalled connection (fact 3).
4. Group beside the registry: two membership sources.
5. Abort slow connections or time out sends: out of scope per the issue.
6. Forget the entry on unsubscribe: re-subscribe loops would start extra sends.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.WebApi | `Core/LivePositionsSubscribers.cs` | new registry |
| F1Server.WebApi | `Core/LivePositionsSubscription.cs` | new per-connection state |
| F1Server.WebApi | `Core/LivePositionsBroadcaster.cs` | per-connection sends, skip, summary |
| F1Server.WebApi | `Core/LivePositionsBroadcasterLog.cs` | new skip log method |
| F1Server.WebApi | `Hubs/LiveSessionHub.cs` | registry instead of group, disconnect, summary |
| F1Server.WebApi | `WebHosting.cs` | `AddSingleton<LivePositionsSubscribers>()` |
| F1Server.Tests | `WebApi/Controllers/RecordingHubContext.cs` | `client:{id}` recipient, `SetSendResult` |

## Signatures (for the Dev's skeleton)

- `public sealed class LivePositionsSubscribers`
  - `public int Count { get; }` (tracked connections, active or not)
  - `public void Subscribe(string connectionId)`
  - `public void Unsubscribe(string connectionId)`
  - `public void Remove(string connectionId)`
  - `public IReadOnlyList<LivePositionsSubscription> GetSubscriptions()`
- `public sealed class LivePositionsSubscription`
  - `public LivePositionsSubscription(string connectionId)`
  - `public string ConnectionId { get; }`
  - `public bool IsSubscribed { get; set; }`
  - `public LivePositionsData? LastSnapshot { get; set; }`
  - `public Task PendingSend { get; set; }`
- `public LivePositionsBroadcaster(F1ServerApplicationData appData, LivePositionsSubscribers subscribers, IHubContext<LiveSessionHub> hub, ILogger<LivePositionsBroadcaster> logger)`
- `internal bool Broadcast(CancellationToken cancellationToken)`
- Deleted: `LivePositionsBroadcaster.BroadcastAsync` (replaced by `Broadcast`, which starts the sends without waiting).
- `public static partial void LivePositionsSnapshotSkipped(this ILogger logger, int skippedCount)` in
  `LivePositionsBroadcasterLog`.
- `public LiveSessionHub(F1ServerApplicationData appData, LivePositionsSubscribers subscribers)`
- `public override Task OnDisconnectedAsync(Exception? exception)` in `LiveSessionHub`
- Deleted: `LiveSessionHub.LivePositionsGroup`.
- Test doubles (Tester, step 5): `public void SetSendResult(string connectionId, Task result)` in `RecordingHubContext`;
  `public TestHubCallerContext(string connectionId, CancellationToken connectionAborted)` in `TestHubCallerContext`
  (its `ConnectionAborted` returns that token; the one-argument constructor keeps `CancellationToken.None`).
- The aborted-connection guard is a statement inside `SubscribeLivePositionsAsync`; its signature is unchanged.

No nested types, at most four parameters, and no names that are keywords of another .NET language. The skeleton
already holds the real `WebHosting` registration.

## Test files

- `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` (extended)
- `F1Server.Tests/WebApi/LivePositionsSubscribersTests.cs` (new)
- `F1Server.Tests/WebApi/LiveSessionHubTests.cs` (extended)

Existing call sites the Tester adapts in step 5:
- the five `new LivePositionsBroadcaster(...)` calls and the `BroadcastAsync` calls in
  `LivePositionsBroadcasterTests.cs`: registry argument, a subscriber registered, `Broadcast`, and `client:{id}`
  recipients instead of `LastGroupName`;
- `new LiveSessionHub(...)` and `CreateHub` in `LiveSessionHubTests.cs`: registry argument, and assertions on the
  registry instead of `GroupChanges` (`LiveSessionHubSubscribeLivePositionsAddsClientToGroupAsync` becomes
  `…RegistersSubscriberAsync`).

Test doubles the Tester extends: `RecordingHubContext` (`client:{id}`, `SetSendResult`, optionally a recipient-aware
wait for AC4) and `F1Server.Tests/WebApi/TestHubCallerContext.cs` (aborted-token constructor).

`RecordingHubContext.LastGroupName` and `GroupChanges` stay, because `IGroupManager` is still implemented. Files no
unit test can cover: none.

## Areas

- `docs/areas/live-session.md` (1810 words, about +60): *The `/live` hub* (the methods register and unregister the
  connection, the recipients column names "the subscribed connections", "A subscription belongs to a connection"),
  the *Live positions* bullet on sending (per connection, at most one pending send, a stalled connection skips
  snapshots and then gets the latest), the client bullet "joins the group" changed to "subscribes", and the limitation at line 131 "after it joined the
  group" changed to "after it subscribed"; link 0024.

## Documentation updates

- Dev: the class summaries of `LivePositionsBroadcaster` (per connection, at most one pending send per subscriber,
  skip) and `LiveSessionHub`.
- Dev: `docs/ARCHITECTURE.md`. In *Live positions*, "sends it to the subscribed clients" becomes per connection, and
  a new bullet "Why per connection" links decision 0024. The `LiveSessionHub` bullet (about line 250) reads
  "register and unregister the connection for the live positions" instead of joining the group. Line 146: "the hub
  group" becomes "the subscriptions". Lines 164-165: the bullet "**Why a subscription group:**" becomes
  "**Why a subscription:**" and keeps its reason.
- Dev: `docs/areas/live-session.md` as in *Areas*.
- Tester: `docs/UNIT_TESTS.md (Test doubles +25 words)`. The `RecordingHubContext` line gets `client:{id}` and
  `SetSendResult`.
- Lead (done with this plan): decision 0024 and its index row; in 0023 (unreleased), "adds the connection to the
  group" is now "registers the connection as a subscriber"; in 0005 (unreleased), *Decision* says "to every
  subscribed connection" instead of "to the group `LivePositions`".
- No README or configuration change. PR: release-notes label (fix).

## Architecture check

"Live updates are broadcast over the `/live` hub to every client; the hub is no RPC endpoint" holds: the hub methods
return nothing, and every subscribed connection receives every snapshot it can take. Packet processing still only
replaces the snapshot reference.

## Security considerations

- [x] No limits on parsed input. The bound is on the server's pending work: one entry per open connection and at
  most one broadcaster send pending per connection, which subscribe/unsubscribe loops cannot raise (AC5). A subscribe that races the disconnect is removed again by
  the `ConnectionAborted` check (fact 11).
- [x] No exception reaches a user: send failures go only to the server log.

## Decision records

- `docs/decisions/0024-live-positions-are-sent-per-connection.md` (Proposed)
- `docs/decisions/0023-a-subscribing-client-receives-the-current-snapshot.md` and
  `docs/decisions/0005-cleared-live-positions-are-sent-as-null.md`: wording of *Decision* edited in place (unreleased).

## Out of scope / follow-ups

- Changing the broadcast interval; actively dropping slow connections (issue).
- Next Steps, proposed linked issue for the orchestrator to create. Title: "LiveSessionController: broadcasts to a
  stalled connection queue up without bound". Body: `LiveSessionController` (`F1Server.WebApi/Controllers/
  LiveSessionController.cs:64,71`) sends `IsLiveSession` and `LiveSessionDataUpdated` to `Clients.All` every second,
  fire-and-forget. A connection that stops reading but keeps pinging collects one waiter per send on its SignalR
  write lock for as long as it stays open, and an anonymous client can do this on purpose. Apply the per-connection
  pending-send rule of decision 0024 (or skip a tick while the previous send is pending), with a test that stalls one
  connection.

## Challenge

Devil's Advocate (mode plan); minor objections only.

1. **AC4 would pass on a wrong build** (`WaitForMessage` returns A's recorded attempt). Accepted: *Tests per
   criterion* now has the test wait for a message addressed to `client:{B}`, publish a second snapshot while A is
   pending, assert that B receives that reference, and assert `ExecuteTask` completed after `StopAsync`.
2. **No hub test for unsubscribe.** Accepted: the adapted `…RegistersSubscriberAsync` keeps the unsubscribe step and
   asserts that `GetSubscriptions()` excludes the connection while `Count` still counts it.
3. **Documents still naming the group.** Accepted. Decision 0005's *Decision* is edited by the Lead (done). The Dev
   edits `docs/ARCHITECTURE.md:146` and the bullet at 164-165 and `docs/areas/live-session.md:131` (*Documentation
   updates*, *Areas*).

## Security review

Security plan review (mode `plan`): no `CHANGES_REQUIRED`; one non-blocking finding with the recommendation "fix now".

- **The entry bound relies on hub calls never pausing before `Subscribe`** (fact 11): option taken is to fix now.
  `SubscribeLivePositionsAsync` checks `Context.ConnectionAborted` right after `Subscribe`, then removes the entry and
  returns (*Approach*). The test `LiveSessionHubSubscribeLivePositionsOnAbortedConnectionRegistersNothingAsync` is
  under AC5, and `TestHubCallerContext` gets an aborted-token constructor (*Signatures*). Reason: the check costs
  one condition, and it keeps the bound from depending on SignalR's dispatch order. That order would change silently
  with a hub filter or `[Authorize]`.
