# Plan: Live positions are sent per connection, so a stalled subscriber delays only itself

Source: Issue #696
Tier: standard — changes how live positions are broadcast (behavior), creates, changes or removes no security control.
Security areas touched: Anonymous Web API and `/live` hub (`LiveSessionHub` gains a disconnect handler and a
per-connection registry; an anonymous client must not be able to make the server hold unbounded pending work)

## Problem / root cause

`F1Server.WebApi/Core/LivePositionsBroadcaster.cs:89-91` awaits `Clients.Group(LivePositionsGroup).SendAsync(...)`
inside the timer loop (lines 108-116). SignalR's group send returns `Task.WhenAll` over the per-connection writes
(fact 1), so one connection whose transport stopped draining keeps the task pending until SignalR aborts that
connection. That takes at least the client timeout, and forever for a client that keeps pinging but never reads.
Meanwhile no snapshot reaches any other subscriber. Skipping snapshots while the group send is pending (the issue's
first design) would leave that symptom as it is. The Product Manager chose per-connection sends (log, escalation
answer).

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
| 11 | `SubscribeLivePositions` can run after `OnDisconnectedAsync` removed the connection (SignalR does not wait for a running hub call); `HubConnectionContext.AbortConnection` cancels `ConnectionAborted` before the disconnect handler runs, so a subscribe checking `Context.ConnectionAborted` after registering and removing its entry then leaves no entry | aspnetcore `main` source read (Security plan review) | confirmed |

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
  stops sends to it, and a disconnect forgets it. A connection keeps its pending send across unsubscribe and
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
| AC2 | `LivePositionsBroadcasterBroadcastWithPendingSendSkipsSnapshot`, `LivePositionsBroadcasterBroadcastAfterPendingSendSendsLatestSnapshot`, `LivePositionsBroadcasterBroadcastClearedDuringPendingSendSendsNullOnce` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC3 | `LivePositionsBroadcasterBroadcastFaultedSendLogsFailureOnce`, `LivePositionsBroadcasterBroadcastCanceledSendLogsNothing` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC4 | `LivePositionsBroadcasterStartWithStalledSubscriberKeepsSendingAsync` | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC5 | `LivePositionsSubscribersSubscribeTwiceKeepsOneSubscription`, `LivePositionsSubscribersUnsubscribeExcludesSubscription`, `LivePositionsSubscribersRemoveForgetsConnection`, `LivePositionsBroadcasterBroadcastResubscribedWithPendingSendStartsNoSecondSend`; `LiveSessionHubSubscribeLivePositionsRegistersSubscriberAsync`, `LiveSessionHubDisconnectRemovesSubscriberAsync`, `LiveSessionHubSubscribeLivePositionsOnAbortedConnectionRegistersNothingAsync` | `F1Server.Tests/WebApi/LivePositionsSubscribersTests.cs`, `LivePositionsBroadcasterTests.cs`, `LiveSessionHubTests.cs` |
| AC6 | existing tests adapted: `LivePositionsBroadcasterBroadcastNewSnapshotSendsOnce`, `…ReplacedSnapshotSendsAgain`, `…WithoutSnapshotSendsNothing`, `…ClearedSnapshotSendsNullOnce`, `LivePositionsBroadcasterStartSendsPublishedSnapshotAsync`, new `LivePositionsBroadcasterBroadcastWithoutSubscribersSendsNothing`; `LiveSessionHubSubscribeLivePositionsWithSnapshotSendsSnapshotToCallerAsync`, `…WithoutSnapshotSendsNothingAsync` | `LivePositionsBroadcasterTests.cs`, `LiveSessionHubTests.cs` |
| AC7 | check: Reviewer reads the summaries and both documents against the code (step 8) | — |

The tests call `Broadcast` directly, so they need no timer. AC4 is the only test that runs the real 100 ms timer, as
the existing start test does. It waits for B's message with `WaitForMessage` and stops with a token that cancels
after `BroadcastTimeout`. The stalled send is a `TaskCompletionSource` task that the test never completes (AC1, AC4)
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
  - Entries are bounded by the open connections.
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
  `ConfigureAwait(false)` and catches `Exception ex when (ex is not OperationCanceledException)` into
  `LivePositionsBroadcastFailed`. A synchronous throw from SignalR is therefore logged the same way, once.
  `ExecuteAsync` calls `Broadcast(stoppingToken)` each tick without try/catch (nothing in `Broadcast` throws any
  more) and does not await pending sends on stop.
- **Hub** `LiveSessionHub` takes the registry. `SubscribeLivePositionsAsync` calls `Subscribe(Context.ConnectionId)`
  and then sends the current snapshot to the caller as today. `UnsubscribeLivePositionsAsync` calls `Unsubscribe` and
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

1. **Skip new snapshots while the group send is pending** (the issue's design): small, but every viewer still
   freezes until SignalR drops the stalled connection (fact 1). Rejected by the Product Manager's answer.
2. **Per-connection sends with one pending send per connection** — chosen: only the stalled connection misses
   snapshots, and pending work is bounded. The cost is one serialization per subscriber and tick, which is small for
   a self-hosted handful of viewers.
3. **Send every snapshot to the group without waiting**: healthy viewers stay current, but writes to a stalled
   connection queue up without bound (fact 3), and the anonymous hub makes that an abuse path.
4. **Keep the SignalR group beside the registry**: two sources of membership that can disagree, and the group
   would no longer be read.
5. **Abort slow connections or time out the send**: the issue rules out dropping slow connections, and choosing a
   timeout adds a value that has to be tuned.
6. **Drop a connection's entry on unsubscribe**: simpler, but a subscribe/unsubscribe loop would start a new send
   to a stalled connection every tick (fact 3).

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
- Test double (Tester, step 5): `public void SetSendResult(string connectionId, Task result)` in `RecordingHubContext`.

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

`RecordingHubContext.LastGroupName` and `GroupChanges` stay, because `IGroupManager` is still implemented. Files no
unit test can cover: none.

## Areas

- `docs/areas/live-session.md` (1810 words, about +60): *The `/live` hub* (the methods register and unregister the
  connection, the recipients column names "the subscribed connections", "A subscription belongs to a connection"),
  the *Live positions* bullet on sending (per connection, at most one pending send, a stalled connection skips
  snapshots and then gets the latest), and the client bullet "joins the group" changed to "subscribes"; link 0024.

## Documentation updates

- Security note (fact 11): `SubscribeLivePositionsAsync` removes the entry again and returns when `Context.ConnectionAborted.IsCancellationRequested` right after `_subscribers.Subscribe(...)`.
- Challenge note 3: the Dev also edits decision 0005's *Decision* ("to every subscribed connection"), the ARCHITECTURE bullet "Why a subscription" and line 146, and `docs/areas/live-session.md:131`.

- Dev: the class summaries of `LivePositionsBroadcaster` (per connection, at most one pending send per subscriber,
  skip) and `LiveSessionHub`.
- Dev: `docs/ARCHITECTURE.md`. In *Live positions*, "sends it to the subscribed clients" becomes per connection, and
  a new bullet "Why per connection" links decision 0024. The `LiveSessionHub` bullet (about line 250) reads
  "register and unregister the connection for the live positions" instead of joining the group.
- Dev: `docs/areas/live-session.md` as in *Areas*.
- Tester: `docs/UNIT_TESTS.md (Test doubles +25 words)`. The `RecordingHubContext` line gets `client:{id}` and
  `SetSendResult`.
- Lead (done with this plan): decision 0024 and its index row; in 0023 (unreleased), "adds the connection to the
  group" is now "registers the connection as a subscriber".
- No README or configuration change. PR: release-notes label (fix).

## Architecture check

The guarantee "Live updates are broadcast over the `/live` SignalR hub to every client; the hub is no RPC endpoint"
holds. The hub's methods still return nothing, and every subscribed connection still receives every snapshot it is
able to take. Packet processing still only replaces the snapshot reference. No multi-database, version or parser
guarantee is touched.

## Security considerations

- [x] No limits on parsed input. The bound is on the server's pending work: one entry per open connection and at
  most one broadcaster send pending per connection, which subscribe/unsubscribe loops cannot raise (AC5).
- [x] No exception reaches a user: send failures go only to the server log.

## Decision records

- `docs/decisions/0024-live-positions-are-sent-per-connection.md` (Proposed)
- `docs/decisions/0023-a-subscribing-client-receives-the-current-snapshot.md`: wording of *Decision* edited in place
  (unreleased).

## Out of scope / follow-ups

- Changing the broadcast interval; actively dropping slow connections (issue).
- Next Steps, proposed linked issue for the orchestrator to create. Title: "LiveSessionController: broadcasts to a
  stalled connection queue up without bound". Body: `LiveSessionController` (`F1Server.WebApi/Controllers/
  LiveSessionController.cs:64,71`) sends `IsLiveSession` and `LiveSessionDataUpdated` to `Clients.All` every second,
  fire-and-forget. A connection that stops reading but keeps pinging collects one waiter per send on its SignalR
  write lock for as long as it stays open, and an anonymous client can do this on purpose. Apply the per-connection
  pending-send rule of decision 0024 (or skip a tick while the previous send is pending), with a test that stalls one
  connection.

## Challenge notes

Devil's Advocate, mode plan, issue #696 (`/home/user/F1-Telemetry/specs/issue-696/plan.md`)

The plan holds up on its main points. I checked these claims against the code:
- **Root cause is real.** `F1Server.WebApi/Core/LivePositionsBroadcaster.cs:89-91` awaits the group send inside the loop at lines 105-115.
- **The sibling path is handled.** `F1Server.WebApi/Controllers/LiveSessionController.cs:64,71` sends to `Clients.All` fire-and-forget, the same unbounded-queue defect. The plan correctly proposes it as a follow-up issue.
- **No group users are missed.** `LivePositionsGroup` is used only in the hub, the broadcaster and the tests. There is one registration at `WebHosting.cs:304`.
- **Decisions 0005 and 0023 are unreleased.** No tag contains 495e2b5 or 69ca11c, so editing them in place is allowed.
- **Choosing per connection is right.** Option 1 would leave every viewer frozen. Keeping the entry on unsubscribe correctly closes the subscribe/unsubscribe loop.
- **Ordering and cleanup are sound.** Registering synchronously before the hub's first await, plus `Remove` on disconnect, keeps entries bounded by the open connections.

Objections:

1. **minor — the AC4 test as described would pass on a wrong build.** `RecordingHubContext.WaitForMessage` (`F1Server.Tests/WebApi/Controllers/RecordingHubContext.cs:66-83`) returns the first message of the method whoever it was sent to. `SendCoreAsync` (lines 272-279) records the stalled subscriber A's attempt before it returns A's never-completing task, so "waits for B's message with WaitForMessage" returns on A's attempt. It would also pass on a loop that hangs on A.
   - Instruction for the Tester: in AC4, wait until a message addressed to `client:{B}` exists. Do that by adding a recipient-aware wait to `RecordingHubContext`, or by polling `GetRecipients` against a deadline.
   - Publish a second snapshot after A's first send is pending, and assert B receives that second snapshot (the same reference) before stopping. Then assert `ExecuteTask` is completed after `StopAsync`.

2. **minor — the hub's unsubscribe wiring has no test under AC5.** The existing `LiveSessionHubSubscribeLivePositionsAddsClientToGroupAsync` (`F1Server.Tests/WebApi/LiveSessionHubTests.cs:31-50`) covers both subscribe and unsubscribe. The plan renames it only to `…RegistersSubscriberAsync`. `LivePositionsSubscribersUnsubscribeExcludesSubscription` tests the registry alone, so a hub whose `UnsubscribeLivePositionsAsync` does nothing would pass.
   - Instruction for the Tester: keep the unsubscribe step in the adapted hub test. After `UnsubscribeLivePositionsAsync`, assert that `GetSubscriptions()` no longer holds the connection and that `Count` still counts it (the entry is kept).

3. **minor — the plan misses three places in the documentation that still name the group.**
   - `docs/decisions/0005-cleared-live-positions-are-sent-as-null.md:26` says the `null` is sent "to the group `LivePositions`". The plan edits only 0023, so 0005 would contradict the code.
   - `docs/ARCHITECTURE.md:146` says "the hub group".
   - `docs/ARCHITECTURE.md:164-165` has the bullet "**Why a subscription group:**".
   - `docs/areas/live-session.md:131` says "then the ones sent after it joined the group". The plan's *Areas* list does not name this line.

   Instructions:
   - Lead: edit 0005's *Decision* in place (unreleased) to say "to every subscribed connection".
   - Dev: rename the ARCHITECTURE bullet to "Why a subscription", keep its reason, and replace "the hub group" with "the subscriptions".
   - Dev: reword live-session.md:131 to "after it subscribed".

## Security notes

### Security plan review: specs/issue-696/plan.md (mode `plan`)

Scope: the plan and `docs/decisions/0024-live-positions-are-sent-per-connection.md`, checked against the anonymous Web API and `/live` hub security area in `.squad/project.md`. I also read the current `F1Server.WebApi/Core/LivePositionsBroadcaster.cs`, `F1Server.WebApi/Hubs/LiveSessionHub.cs`, `F1Server.WebApi/WebHosting.cs` (a plain `AddSignalR()` at line 311, with no hub filters and no authorization) and the SignalR server source (see the evidence under the finding).

**Tier.** `standard` is right. The bound of one pending send per connection keeps an anonymous client from making the server hold more and more pending work. That is a resource bound, the same kind as a size bound, not a guard that decides what an attacker may reach. No authentication, CORS, route or exposure changes. The security area is listed under *Security areas touched*, and the plan touches no other area: no logging of external data, since the skip log carries only a count and connection ids are not logged.

**What I checked and found sound:**
- **One pending send per connection.** `Unsubscribe` keeps the entry, so a client cannot start a second send to a stalled connection by unsubscribing and subscribing again (AC5, option 6). The hub's own send on subscribe is limited by `MaximumParallelInvocationsPerClient` = 1 (fact 5). So a stalled connection has at most two writes waiting, and that number does not grow over time.
- **What the server keeps in memory.** Each entry holds `LastSnapshot` and the `PendingSend` task, which also holds the snapshot. Both go away when the entry is removed. After `Remove`, the task still waiting on SignalR is completed by the abort: `AbortAllowReconnect` calls `Transport.Output.CancelPendingFlush()`. Connections that never subscribe get no entry.
- **Tests that pin the bound.** AC2 and AC5 (`…ResubscribedWithPendingSendStartsNoSecondSend`) each check one attempt per stalled connection through `RecordingHubContext.SetSendResult` / `CountMessages`.
- **Faults.** Send faults go only to the server log (AC3), and `Broadcast` no longer throws.
- **Out of scope.** The unbounded fire-and-forget sends of `LiveSessionController` to every client were already there before this change. The plan correctly proposes them as a linked follow-up issue.

#### Findings

[NON-BLOCKING] Plan, *Approach*, "Entries are bounded by the open connections" (also *Resource bound* and *Security considerations*). This bound only holds if no `SubscribeLivePositions` call can register a connection after `OnDisconnectedAsync` has removed it. Otherwise each such connection leaves an entry that is never removed, and an anonymous client could repeat "subscribe, then close" to grow the registry. The plan neither states nor verifies this assumption, and the *Verified facts* table does not mention it.
- **What the source shows.** The bound holds today, but only by accident:
  - `HubOnDisconnectedAsync` does not wait for a hub call that is still running. It calls `_ = connection.ActiveInvocationLimit.TryAcquire();` and goes on to `_dispatcher.OnDisconnectedAsync` (HubConnectionHandler.cs lines 446–453).
  - A hub call is started without being awaited: `ChannelBasedSemaphore.RunAsync` → `_ = RunTask(callback, state)`.
  - So the order is only safe because everything from that start up to the hub method's first statement runs without pausing. That is true only while there is no authorization metadata (`IsHubMethodAuthorized` returns `TaskCache.True`), no hub filter (`_invokeMiddleware`) and no streaming method.
  - Adding an `[Authorize]` or a hub filter later would break the bound without anyone noticing.
- **Smallest fix.** Make the bound independent of that order:
  - In `SubscribeLivePositionsAsync`, right after `_subscribers.Subscribe(Context.ConnectionId)`, add `if (Context.ConnectionAborted.IsCancellationRequested) { _subscribers.Remove(Context.ConnectionId); return; }`.
  - This works because `HubConnectionContext.AbortConnection` cancels `_connectionAbortedTokenSource` before it sets `_abortCompletedTcs`, and `HubOnDisconnectedAsync` awaits `connection.AbortAsync()` (which waits for `_abortCompletedTcs`) before `OnDisconnectedAsync`. Any `Subscribe` that runs after `Remove` therefore sees the token already cancelled.
  - Add the test `LiveSessionHubSubscribeLivePositionsOnAbortedConnectionRegistersNothingAsync` under AC5 (a hub caller context whose `ConnectionAborted` is already cancelled; then `Count` is 0).
  - Add fact 11 recording the read below.

  Recommendation: fix now

**Evidence** (source read, not a runtime measurement; aspnetcore `main`, as the plan's facts 1–4 use):
```
B=https://raw.githubusercontent.com/dotnet/aspnetcore/main/src/SignalR/server/Core/src
curl -sS -o HubConnectionHandler.cs $B/HubConnectionHandler.cs        # 587 lines
curl -sS -o DefaultHubDispatcher.cs $B/Internal/DefaultHubDispatcher.cs # 1055 lines
curl -sS -o ChannelBasedSemaphore.cs $B/Internal/ChannelBasedSemaphore.cs
curl -sS -o HubConnectionContext.cs $B/HubConnectionContext.cs
```
Relevant lines:
- HubConnectionHandler.cs 444–453: `await connection.AbortAsync();` … `_ = connection.ActiveInvocationLimit.TryAcquire();` … `await _dispatcher.OnDisconnectedAsync(connection, disconnectException);`
- ChannelBasedSemaphore.cs: `if (TryAcquire()) { _ = RunTask(callback, state); return ValueTask.CompletedTask; }`
- DefaultHubDispatcher.cs 774–776: `if (descriptor.AuthorizationMetadata.Count == 0) { return TaskCache.True; }`
- HubConnectionContext.cs 873–898: `_connectionAbortedTokenSource.Cancel();` then `InnerAbortConnection` → `_abortCompletedTcs.TrySetResult();`

The files are in /tmp/claude-0/s/667850699282/scratchpad/aspnet/. No other findings. Decision 0024 is consistent with the plan on the security points.
