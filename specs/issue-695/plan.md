# Plan: Live positions: send the current snapshot on subscribe and clear the map when the session ends

Source: Issue #695
Tier: standard — a behavior change of the `/live` hub (a new message to the subscribing caller) and of the track map, no security control created, changed or removed.
Security areas touched: Anonymous Web API and `/live` hub (`SubscribeLivePositions` now sends data to its anonymous caller)

## Problem / root cause

1. **No initial state.** `LiveSessionHub.SubscribeLivePositionsAsync` (`F1Server.WebApi/Hubs/LiveSessionHub.cs:27-30`)
   only joins the group. `LivePositionsBroadcaster.BroadcastAsync` (`F1Server.WebApi/Core/LivePositionsBroadcaster.cs:78-94`)
   skips a snapshot it already sent (`ReferenceEquals`), and no snapshot is created while the session time stands
   still, so a client joining during a pause draws nothing.
2. **Terminal state — server side already fixed.** Since issue #725 the broadcaster sends `LivePositionsUpdated` with
   `null` once after a clear (decision [0005](../../docs/decisions/0005-cleared-live-positions-are-sent-as-null.md),
   test `LivePositionsBroadcasterBroadcastClearedSnapshotSendsNullOnceAsync`), and `SignalrService` forwards it. What
   remains is the track map: `TrackMapComponent.handleLivePositions` (`F1ServerApp/src/app/trackmap/trackmap.component.ts`)
   stores `null` and returns, so the cars vanish but `geometry` keeps the old outline, the SVG stays on screen and the
   waiting text never shows (pinned today by the spec test "removes the cars and keeps the outline when the snapshot
   is cleared").

The issue's new message `LivePositionsCleared` is not built: it contradicts accepted record 0005 (see *Options
considered*); the issue's acceptance criterion on "the cleared message" is met by the `null` message.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Subscribe only joins the group | `LiveSessionHub.cs:27-30` | confirmed |
| 2 | Broadcaster ignores `null` (issue) | `LivePositionsBroadcaster.cs:78-94` sends `null` once after a sent snapshot; tests at `LivePositionsBroadcasterTests.cs:115,135` | refuted |
| 3 | Frontend clears only on own unsubscribe (issue) | `signalr.service.ts` handler `livepositionsupdated` forwards `null`; spec "forwards a cleared snapshot as null" | refuted |
| 4 | The snapshot is cleared in three places | `PacketProcessor.cs:642` directly, `:788` and `:831` through `F1ServerApplicationData.ClearLiveSession()` | confirmed |
| 5 | `F1ServerApplicationData` is a singleton of the web host | `WebHosting.cs:300-302` | confirmed |
| 6 | `LivePositionsMethod` is a public constant | `LivePositionsBroadcaster.cs:20` | confirmed |
| 7 | On a cleared snapshot the map keeps the outline and shows no waiting text | `trackmap.component.ts` `handleLivePositions` returns on `null`; template shows the waiting text only when `geometry()` is `null` | confirmed |
| 8 | `Hub.Clients` is an `IHubCallerClients`, whose own `Caller` (an `ISingleClientProxy`) hides the generic one, so `Clients.Caller` in the hub binds to it | `Microsoft.AspNetCore.SignalR.Core.xml` (App.Ref 10.0.16) lists `P:IHubCallerClients.Caller` beside `P:IHubCallerClients`1.Caller` | confirmed |
| 9 | `RecordingHubContext` implements `IHubClients`, not `IHubCallerClients` | `F1Server.Tests/WebApi/Controllers/RecordingHubContext.cs:12` | confirmed |
| 10 | The demo connection needs no change: `invoke` only tracks the subscription | `demo-hub-connection.ts:102-114` | confirmed |
| 11 | `EnableDetailedErrors` is not set, so a hub error reaches the caller without exception text | `grep -rn EnableDetailedErrors F1Server*`: no hit; `AddSignalR()` without options at `WebHosting.cs:311` | confirmed |

## Acceptance criteria

- AC1: `SubscribeLivePositions` with a current snapshot adds the connection to the group `LivePositions` and sends
  `LivePositionsUpdated` with that same snapshot instance once, addressed to the caller only (no group, no other
  client).
- AC2: `SubscribeLivePositions` without a snapshot adds the connection to the group and sends no message.
- AC3: When the track map receives `null`, it shows no car, no legend and no outline, shows "Waiting for live
  positions...", and drops a pending outline request so that its late answer changes nothing.
- AC4: After `null`, the next snapshot requests the outline again, also for the same track and game version.
- AC5: `docs/ARCHITECTURE.md` (*Live positions*, *Web API & real-time updates*) and `docs/areas/live-session.md`
  state the snapshot sent on subscribe and the map's reaction to `null`.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `LiveSessionHubSubscribeLivePositionsWithSnapshotSendsSnapshotToCallerAsync` | `F1Server.Tests/WebApi/LiveSessionHubTests.cs` |
| AC2 | `LiveSessionHubSubscribeLivePositionsWithoutSnapshotSendsNothingAsync` | `F1Server.Tests/WebApi/LiveSessionHubTests.cs` |
| AC3 | 'removes the cars and the outline and waits when the snapshot is cleared' (the adapted test "removes the cars and keeps the outline when the snapshot is cleared"); 'drops a pending outline request when the snapshot is cleared' | `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC4 | 'loads the outline again after a cleared snapshot on the same track' | `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC5 | check: the Reviewer reads both documents against the built code in step 8 | — |

AC1's test sets a snapshot on a real `F1ServerApplicationData`, asserts the group change, `GetArguments` with one
message whose argument is `AreSame` the snapshot, and that it went to `Caller`. AC2's test asserts the group change
and `CountMessages(LivePositionsMethod) == 0`. AC3's second test: snapshot → outline request open → `null` → the
request is cancelled (`TestRequest.cancelled`), the waiting text shows.

## Approach

**Hub.** `LiveSessionHub` gets constructor injection of `F1ServerApplicationData` into `_appData` (private readonly,
XML doc). `SubscribeLivePositionsAsync` becomes `async`: `await Groups.AddToGroupAsync(...)` first, **then** read
`_appData.LivePositions` once into a local, and if not `null`, `await Clients.Caller.SendAsync(LivePositionsBroadcaster.LivePositionsMethod, snapshot)`
(both with `.ConfigureAwait(false)`). Join before read, so no snapshot published in between is missed; the read once,
so the checked and the sent value are the same. Update the class summary (it says only subscribed clients receive the
positions; add that a subscriber gets the current one at once). The accepted ordering limit is in record 0023.

**Track map.** In `handleLivePositions`, on `null`: set `livePositions` to `null`, unsubscribe `shapeSubscription`,
`geometry.set(null)`, `shapeKey = ''`, `state.set('waiting')`, return. A snapshot with `trackDbId <= 0` keeps today's
behavior. Layout: unchanged — the existing waiting text of the template's `@default` case.

No change to `LivePositionsBroadcaster`, `SignalrService` or the demo connection.

Early draft PR: no

## Options considered

- **New message `LivePositionsCleared` (the issue's proposal)** — lost: record 0005 (accepted) weighed exactly this as
  its option 2 and chose `null` through `LivePositionsUpdated`, already built and tested; the issue predates it.
  Reopening it adds a second handler for the same state and changes a shipped contract for no user-visible gain.
- **Snapshot on subscribe through the broadcaster, returned by the hub method, or repeated periodically** — lost, see
  record 0023 *Options considered* (2–4): coupling and delay, RPC on a broadcast hub, repeated traffic while paused.
- **Keep the outline after a clear (today's AC8 of #725)** — lost: the issue asks for the waiting state after the
  session ends; an outline without cars and without explanation reads as a broken map.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.WebApi | `Hubs/LiveSessionHub.cs` | constructor, field, subscribe sends the current snapshot |
| F1ServerApp | `src/app/trackmap/trackmap.component.ts` | reset on `null` |
| F1Server.Tests | `WebApi/LiveSessionHubTests.cs`, `WebApi/Controllers/RecordingHubContext.cs` | tests, double extension |
| F1ServerApp | `src/app/trackmap/trackmap.component.spec.ts` | tests |

## Signatures (for the Dev's skeleton)

- `public LiveSessionHub(F1ServerApplicationData appData)` — new; replaces the implicit parameterless constructor.

`public Task SubscribeLivePositionsAsync()` keeps its signature (it becomes `async`, body only). The private field
and the track map change carry no API. The registration exists already (`MapHub<LiveSessionHub>`, singleton
`F1ServerApplicationData`).

## Test files

- `F1Server.Tests/WebApi/LiveSessionHubTests.cs`
- `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts`

Test double (Tester): `RecordingHubContext` also implements `IHubCallerClients` (explicitly the
`ISingleClientProxy IHubCallerClients.Caller`, fact 8; `Others`, `OthersInGroup` as needed) and records the
recipient of each message (caller, group name or all), so AC1 can assert the caller-only address. Existing users
(`LivePositionsBroadcasterTests`, `LiveSessionControllerTests`, `HealthControllerTests`) keep working unchanged.

Existing call sites: `new LiveSessionHub()` in `LiveSessionHubTests.cs:39` — the Dev adapts it in step 4 to
`new LiveSessionHub(new F1ServerApplicationData())` (old constructor gone); the test keeps its assertions (no
snapshot: AC2's path, input unchanged). The spec test "removes the cars and keeps the outline when the snapshot is
cleared" is adapted by the Tester in step 5 (AC3).

Files no unit test can cover: none.

## Areas

- `docs/areas/live-session.md` (1676 words, +90 words): *The `/live` hub* — `SubscribeLivePositions` also sends the
  current snapshot to the caller; the messages table's recipients of `LivePositionsUpdated` add "the subscribing
  client once"; *Live positions* — a bullet on the snapshot on subscribe (may arrive twice; the order limit of record
  0023); *Live view* — the `null` bullet: cars, legend and outline removed, waiting text, pending outline request
  dropped, the next snapshot requests the outline again; *Limits and errors* — replace "A client cannot request a
  snapshot; it only receives the ones sent after it joined the group."; *Related decisions* — add 0023.

## Documentation updates

- `docs/areas/live-session.md` — as *Areas* (Dev).
- `docs/ARCHITECTURE.md` — *Live positions*: a bullet "Why the snapshot is sent on subscribe" linking record 0023;
  *Web API & real-time updates*, the `LiveSessionHub` bullet: joining the group also sends the current snapshot to
  the caller, the hub methods still return nothing (Dev).
- `docs/UNIT_TESTS.md` (Test doubles +20 words) — the `RecordingHubContext` line: also an `IHubCallerClients`,
  recording each message's recipient (Tester).
- No changelog file exists; release notes come from the PR label (`bug`).

Sweep: `README.md:13` (live view in general) and `docs/areas/track-shapes.md:118` (points to live-session) need no
change; `.squad/project.md` stays true (below).

## Architecture check

The guarantee "Live updates are broadcast over the `/live` SignalR hub to every client; the hub is no RPC endpoint"
holds: the hub methods return nothing, the snapshot is the same pushed message, sent to a connection that has just
joined the group, and the Product Manager asked for exactly this in the issue. The packet thread still only replaces
the reference; no slow client delays it (the hub send runs on the caller's invocation). Multi-database support,
observability: untouched.

## Security considerations

- [x] No limits: no parsed input; the hub method takes no arguments.
- [x] Exceptions reaching a user: none — a failing `SendAsync` faults the hub invocation, which SignalR reports to the
  caller as a generic hub error without the exception text (`EnableDetailedErrors` is not set).

The caller receives only what it would receive as a group member at the next broadcast; no new data is exposed to
anonymous clients.

## Decision records

- `docs/decisions/0023-a-subscribing-client-receives-the-current-snapshot.md` (Proposed)

## Out of scope / follow-ups

- The ordering window of record 0023 (option 2 would close it); no issue unless it is observed.
- The demo build replays its own positions and needs no initial snapshot.

## Challenge notes

### Devil's Advocate, plan challenge: issue #695 (`/home/user/F1-Telemetry/specs/issue-695/plan.md`)

The plan holds up. I found no major objections and two minor ones.

**Claims I checked in the code:**
- **Subscribe only joins the group:** confirmed (`F1Server.WebApi/Hubs/LiveSessionHub.cs:27-30`).
- **The issue's claim that the broadcaster ignores `null` is wrong:** `BroadcastAsync` (`F1Server.WebApi/Core/LivePositionsBroadcaster.cs:78-94`) compares by `ReferenceEquals` and sends `null` once after a clear.
- **Not building `LivePositionsCleared` is right:** accepted record `docs/decisions/0005-cleared-live-positions-are-sent-as-null.md` weighed exactly that message as its option 2 and rejected it.
- **The track map keeps the outline on `null`:** confirmed (`F1ServerApp/src/app/trackmap/trackmap.component.ts:91-96`). The template shows the waiting text only when `geometry()` is null (`trackmap.component.html:1,32`), so the planned `geometry.set(null)`, `shapeKey = ''` and `state.set('waiting')` give the waiting state.
- **AC4 holds:** clearing `shapeKey` makes the next snapshot request the outline again (`trackmap.component.ts:102`).
- **No other consumer of `livePositions$`:** a search finds only `TrackMapComponent`, so the new `null` handling has no sibling path. The initial `null` from the BehaviorSubject (`signalr.service.ts:16`) goes through the new branch harmlessly.
- **`RecordingHubContext` implements only `IHubClients`:** confirmed (`F1Server.Tests/WebApi/Controllers/RecordingHubContext.cs:12`). It returns `this` for every proxy, so the plan is right that the Tester must add recipient recording for AC1.
- **The only `new LiveSessionHub()` call** is at `F1Server.Tests/WebApi/LiveSessionHubTests.cs:39`.
- **The outdated doc lines are covered by the plan's *Areas* section:** `docs/areas/live-session.md:24`, `:108` ("the outline stays") and `:124` ("A client cannot request a snapshot").
- **The ordering window** is stated openly in record 0023's *Consequences*.

**Objections:**

1. `minor`: `docs/ARCHITECTURE.md:153-155` (*Live positions*, "Why the processing thread never waits") says "sending is the broadcaster's job". After this change the hub also sends, so the sentence becomes partly false, and the plan's documentation list does not name this bullet. Why minor: a doc sentence the Dev can fix without a plan change. Instruction for the Dev: reword the bullet so the packet thread still only replaces the reference, sending is done by the broadcaster and, on subscribe, by the hub for the caller, and neither delays packet processing.

2. `minor`: record 0023 accepts a window in which a subscriber who joins during a session end keeps the old session's cars until the next session starts. That is the frozen-dots symptom of this issue, only rarer. The record lists four options but not a cheap fifth one inside option 1: after the caller send, read `_appData.LivePositions` again and, if the reference changed, send that newer value (including `null`) to the caller once more. This narrows the window but does not close it. Why minor: the window is very small and already accepted in writing, so the plan does not build the wrong thing. Instruction for the Lead: add this option to 0023's *Options considered* with a reason to adopt or reject it. If it is adopted, the Dev adds it to `SubscribeLivePositionsAsync` and the Tester adds a case where the snapshot changes between the hub's read and its send.

## Security notes

Security review, mode `plan`: /home/user/F1-Telemetry/specs/issue-695/plan.md (Issue #695)

**Result: approved, no blocking and no non-blocking findings.**

**Tier and areas**
- Tier `standard` is correct. The change adds no security control and does not change or remove one: no authentication, CORS, HTTP verb rules, limits or validation are touched.
- *Security areas touched* lists "Anonymous Web API and `/live` hub", which is right. No other area applies:
  - The hub method takes no input, so nothing new is parsed.
  - Nothing new is logged, and there are no outbound calls, file writes, credentials, or CI, Docker or dependency changes.
  - The track map change is client-side state handling only.

**Data exposure**
- `SubscribeLivePositions` already puts any anonymous connection in the `LivePositions` group. That group receives every snapshot, including `null`.
- The new caller-only send (`Clients.Caller.SendAsync(LivePositionsMethod, snapshot)`) delivers the same `LivePositionsData` instance the caller would get at the next broadcast. Its fields are session/track/game-version ids, session time, frame id and car positions (/home/user/F1-Telemetry/F1Server.Data/LivePositionsData.cs).
- So no new data reaches anonymous clients, and the plan's claim holds.
- Reading `_appData.LivePositions` once into a local and sending that is correct: the checked value and the sent value are the same reference. Joining the group before the read is also correct.

**Exception text reaching the caller (plan fact 11, *Security considerations*)**
This rests on library behavior, so I measured it once.
- `grep -rn "EnableDetailedErrors\|HubOptions\|AddHubOptions" --include=*.cs --include=*.json .` had no hits. `AddSignalR()` is called without options (/home/user/F1-Telemetry/F1Server.WebApi/WebHosting.cs).
- I wrote a minimal app in /tmp/claude-0/s/109042088405/scratchpad/sigr/Program.cs: `net11.0`, SDK 11.0.101, `AddSignalR()` with defaults. Its hub method `SubscribeLivePositions` joins a group and then throws `InvalidOperationException("SECRET-DETAIL")`. A raw `ClientWebSocket` client ran the JSON-protocol handshake and invoked it.
- Command: `dotnet run` in that folder. Output:
  ```
  HS: {}
  R1: {"type":3,"invocationId":"1","error":"An unexpected error occurred invoking 'SubscribeLivePositions' on the server."}
  ```
- The exception text does not reach the caller, so the plan's claim is confirmed.

**Test double**
The `RecordingHubContext` extension is a recording fake of `IHubCallerClients`. It models no security property, so no measurement is needed. Plan fact 8 (`Clients.Caller` binds to `ISingleClientProxy`) is a binding question and the Tester's AC1 test pins it.

**Observation only (not a finding)**
Each `SubscribeLivePositions` call now makes one snapshot send to the calling connection. An anonymous client looping the call gets one small message per call, only to itself. That is no amplification toward third parties and is no worse than the existing anonymous REST endpoints. Rate limiting of the anonymous surface would be general hardening and belongs in an issue if it is wanted at all.
