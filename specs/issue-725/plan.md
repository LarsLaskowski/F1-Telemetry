# Plan: Web API caches failed loads and serves stale live data

Source: Issue #725
Tier: standard — five behavior fixes in the Web API, the packet processing and the web app; no security control is created, changed or removed.
Security areas touched: Anonymous Web API and `/live` hub (a new `null` payload of `LivePositionsUpdated`, a changed status code of `GET api/Tracks/Track/{trackId}`, the `SessionsController` DELETE action gains a cache invalidation; verbs, CORS and routes unchanged)

## Problem / root cause

1. `SessionsController.GetSessions` (`F1Server.WebApi/Controllers/SessionsController.cs:68-91`) catches a load failure
   and still calls `_cache.Set(..., sessions = [], 5 min)` at line 90; nothing removes the entry when the set of
   finished sessions changes.
2. `AddHybridCache` (`F1Server.WebApi/WebHosting.cs:291-298`) has no consumer; the controller injects `IMemoryCache`.
3. `PacketProcessor` resets `LiveSessionId` and `LivePositions` but never `LiveSessionData` in
   `RemoveInvalidSessionFromDatabase` (`F1Server.Service/Runtime/PacketProcessor.cs:713-718`) and `CheckNewSession`
   (`:744-750`); it is only replaced once the new session is stored (`:476-480`).
4. `LivePositionsBroadcaster.BroadcastAsync` (`F1Server.WebApi/Core/LivePositionsBroadcaster.cs:81`) returns early on a
   `null` snapshot, so a clear is never sent.
5. `TracksController.GetTrack` (`F1Server.WebApi/Controllers/TracksController.cs:81`) returns `Ok(trackData)`; ASP.NET
   Core answers `Ok(null)` with `204 No Content`.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The failed list load is cached for 5 minutes | `SessionsController.cs:70-90`: `sessions = []`, catch, unconditional `_cache.Set` | confirmed |
| 2 | The list holds finished sessions only, so a session enters it when it finishes, not when it starts | `SessionService.cs:45` `Where(s => s.Session.DbIsFinished == 1)`; finishing in `SessionRuntimeData.FinishSession` (`:189-191`), called only from `PacketProcessor.cs:428` | confirmed |
| 3 | Sessions leave the list by `DELETE api/Sessions/DeleteSession` and by the invalid-session removal; the delete removes `SessionAttributes` (joined by the list) before the session row, so even a failing delete can change the list | `SessionService.cs:376-405`, `PacketProcessor.cs:688-719` | confirmed |
| 4 | `HybridCache` is registered and has no consumer; `IMemoryCache` is used only by `SessionsController` | grep `HybridCache`/`IMemoryCache` over `*.cs` | confirmed |
| 5 | The packet processing and the web host have separate service providers and share the `F1ServerApplicationData` instance | `WebHosting.StartWebHosting` builds its own `WebApplication` and registers the instance from the service provider (`WebHosting.cs:279-281`); `PacketProcessor` resolves it from the service's provider (`:62`) | confirmed |
| 6 | `LiveSessionData` is never cleared; the tick sends it whenever it is not null, `GET api/LiveSessionData` maps it | grep `LiveSessionData =`: only `PacketProcessor.cs:479`; `LiveSessionController.cs:67-71`; `LiveSessionDataController.cs:56-58` | confirmed |
| 7 | Both live readers read `_appData.LiveSessionData` twice (check, then use), so a clear between the reads sends or maps `null` | `LiveSessionController.cs:67-69`, `LiveSessionDataController.cs:56-58` | confirmed |
| 8 | The broadcaster skips a `null` snapshot | `LivePositionsBroadcaster.cs:81` | confirmed |
| 9 | The web app forwards a received `LivePositionsUpdated` argument unchanged while subscribed; the track map draws no cars for `null` and keeps its outline | `signalr.service.ts:48-54`; `trackmap.component.ts:32-33,89-96` | confirmed |
| 10 | `GetTrack` returns `Ok(null)` for an unknown id; the existing test asserts only a `null` value | `TracksController.cs:75-81`; `TracksControllerTests.cs:117-124` | confirmed |
| 11 | The web app loads `api/tracks/track/{id}` per championship track; its error handler neither counts the track nor resolves, so with a `404` the championship's tracks never finish loading | `championshipviewdata.ts:80-115` (`error: (err) => { console.error(err); }`) | confirmed |
| 12 | HybridCache does not store a value above `MaximumPayloadBytes` (default 1 MiB) and logs it | package XML doc, `HybridCacheOptions.MaximumPayloadBytes` (Microsoft.Extensions.Caching.Hybrid 11.0.1) | confirmed |
| 13 | HybridCache's `GetOrCreateAsync` rethrows a factory exception and stores nothing; a hit of a mutable type returns a deserialized copy with all `SessionViewData` properties | to verify: the Tester's AC1 and AC2 tests (step 5) measure it with the real `HybridCache` from `AddHybridCache()` | unverified |
| 14 | Related defect (follow-up 2): when the invalid-session removal fails, `LiveSessionId` is set to `0` and the same `ProcessPacket` call restores id and data of the not-removed session (`:476-480`); the session is not retried | `PacketProcessor.cs:460-480,688-719` | confirmed |

## Acceptance criteria

- AC1: A failed load of the session list is not cached: `GET api/Sessions` answers that request with an empty page
  (as documented today), and the next request loads again and returns the finished sessions.
- AC2: `GET api/Sessions` serves the list from `HybridCache` while `F1ServerApplicationData.SessionListVersion` is
  unchanged (one load for two requests) and loads again after `InvalidateSessionList()`, then containing a session
  finished in between.
- AC3: `DELETE api/Sessions/DeleteSession/...` increments `SessionListVersion` once per request, for a deleted session
  and for a request that matches no session (the increment sits in a `finally`, so a throwing call increments too).
- AC4: The packet processing increments `SessionListVersion` when finishing a session sets it finished and when an
  invalid session was removed from the database.
- AC5: `F1Server.WebApi` uses no `IMemoryCache`; the HybridCache registration stays and is used by the session list.
- AC6: `F1ServerApplicationData.ClearLiveSession()` sets `LiveSessionId` to `0` and `LiveSessionData` and
  `LivePositions` to `null`; the packet processing calls it when a new recorded session starts and when an invalid
  session is removed, so after the removal `LiveSessionData` is `null`, and after a new session is stored it is that
  session's data.
- AC7: The broadcaster sends `LivePositionsUpdated` with `null` to the group `LivePositions` exactly once when the last
  sent snapshot was cleared; without any snapshot since start it sends nothing.
- AC8: The web app passes a `null` `LivePositionsUpdated` to its live positions stream, and the track map then shows
  no cars and keeps the outline.
- AC9: `GET api/Tracks/Track/{trackId}` answers `404 Not Found` for an unknown track id.
- AC10: On the championships page a track whose request fails (`404` or another error) is left out, and loading the
  championship's tracks still finishes.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `SessionsControllerGetSessionsAfterFailedLoadLoadsAgain` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC2 | `SessionsControllerGetSessionsTwiceLoadsOnce`, `SessionsControllerGetSessionsAfterInvalidationReturnsFinishedSession` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC3 | `SessionsControllerDeleteSessionInvalidatesSessionList` (`DataRow`: matching and wrong session code) | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC4 | `PacketProcessorProcessPacketFinishedSessionInvalidatesSessionList`, `PacketProcessorProcessPacketInvalidSessionInvalidatesSessionList` | `F1Server.Tests/Runtime/PacketProcessorSessionChangeTests.cs`, `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs` |
| AC5 | check: Reviewer — no `IMemoryCache` in `F1Server.WebApi` (`git grep`); AC1/AC2 tests construct the controller with the HybridCache of `AddHybridCache()` | — |
| AC6 | `F1ServerApplicationDataClearLiveSessionClearsLiveState`, `PacketProcessorProcessPacketInvalidSessionClearsLiveSessionData`, `PacketProcessorProcessPacketNewSessionReplacesLiveSessionData` | `F1Server.Tests/Data/F1ServerApplicationDataTests.cs`, `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs`, `F1Server.Tests/Runtime/PacketProcessorSessionChangeTests.cs` |
| AC7 | `LivePositionsBroadcasterBroadcastClearedSnapshotSendsNullOnceAsync` (existing `...WithoutSnapshotSendsNothingAsync` kept) | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC8 | Vitest `forwards a cleared snapshot as null`; `removes the cars and keeps the outline when the snapshot is cleared` | `F1ServerApp/src/app/services/signalr.service.spec.ts`, `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC9 | `TracksControllerGetUnknownTrackReturnsNotFound` (renamed and adapted from `TracksControllerGetUnknownTrackReturnsNull`) | `F1Server.Tests/WebApi/Controllers/TracksControllerTests.cs` |
| AC10 | Vitest `finishes loading the tracks when a track is not found`, `finishes loading the tracks when a track request fails` | `F1ServerApp/src/app/data/championshipviewdata.spec.ts` |

The Vitest specs run with *Frontend test* (`.squad/stack.md`), by the Tester before handing back and in CI's *Build
Angular app* job; they are outside the .NET coverage gate.

## Approach

**Session list (AC1–AC5, [decision 0004](../../docs/decisions/0004-session-list-cache-keyed-by-a-change-counter.md)).**
`F1ServerApplicationData` gets a private `long` counter: `SessionListVersion` reads it with `Interlocked.Read`,
`InvalidateSessionList()` increments it with `Interlocked.Increment`. `SessionsController` takes `HybridCache` and
`F1ServerApplicationData` instead of `IMemoryCache`; `GetSessions` builds the key `Sessions/{version}`
(invariant culture) **before** loading, then `await _cache.GetOrCreateAsync(key, factory)` around
`_sessionService.GetSessionsAsync()` inside the existing try/catch: on an exception it logs, sets the activity error
and pages an empty list (nothing is stored). Expiration stays the registered 5-minute default. `DeleteSession` calls
`_appData.InvalidateSessionList()` in a `finally` after the service call. `PacketProcessor`: after `Session.FinishSession()`
(`:428`) it invalidates when `Session.IsFinished` is true (a private helper keeps `ProcessPacketInternal` short); in
`RemoveInvalidSessionFromDatabase` it invalidates inside the `isRemoved` branch beside
`FastestLapPerSessionCache.RemoveSession`. `SessionService.GetSessionsAsync` becomes `virtual` so the test double can
fail it.

**Live session data (AC6).** `F1ServerApplicationData.ClearLiveSession()` is the one home of the shared reset;
`CheckNewSession` replaces its `LiveSessionId = 0` / `LivePositions = null` lines by the call (keeping
`IsLiveSession = true`, `IsActiveSession = true`), `RemoveInvalidSessionFromDatabase` likewise (keeping
`IsLiveSession = false`). The session-end reset in `PreProcessEvents` stays as it is: id and data of a finished session
remain until the next session, as documented. `LiveSessionController`'s tick and `LiveSessionDataController.Get` read
`_appData.LiveSessionData` once into a local (fact 7). While it is `null` the tick sends no `LiveSessionDataUpdated`
(unchanged rule); a live view left open is the follow-up below.

**Live positions (AC7, AC8, [decision 0005](../../docs/decisions/0005-cleared-live-positions-are-sent-as-null.md)).**
`BroadcastAsync` drops the `snapshot is null ||` condition: it returns `false` only when the snapshot is the same
reference as `_lastSnapshot` (both `null` at start), otherwise it remembers and sends it, `null` included. The web app's
`livepositionsupdated` handler types its argument `LivePositionsApiData | null`; no other frontend code changes.

**Track (AC9, AC10).** `GetTrack` returns `NotFound()` when `trackData is null`, like the shape endpoints.
`championshipviewdata.ts` counts a track as done in a shared local function called from `complete` and from `error`
(which still logs), so the promise resolves with the tracks that loaded.

New user-visible output: none beyond the `404` status and the `null` message.

Early draft PR: no

## Options considered

1. Use `HybridCache` for the session list (chosen) vs. remove its registration and keep `IMemoryCache` — the issue
   offers both; removing loses the documented distributed-cache path and the shared load on concurrent misses, and
   needs an explicit `AddMemoryCache` (decision 0004).
2. Change counter in `F1ServerApplicationData` (chosen) vs. removing the cache entry at each change point — the packet
   processing cannot reach the web host's cache, and a removal during a running load is undone (decision 0004).
3. No session list cache — every page request would load and sort all finished sessions (decision 0004).
4. `LivePositionsUpdated` with `null` (chosen) vs. a new message `LivePositionsCleared` — a second message and handler
   for the same state (decision 0005).
5. Announcing cleared live session data to open live views now — needs a client-side reset of the live view, a
   separate behavior; split into a follow-up (below).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.Data | `F1ServerApplicationData.cs` | counter, `SessionListVersion`, `InvalidateSessionList`, `ClearLiveSession` |
| F1Server.Service | `Sessions/SessionService.cs` | `GetSessionsAsync` virtual |
| F1Server.Service | `Runtime/PacketProcessor.cs` | invalidation after finish and removal; `ClearLiveSession` at both resets |
| F1Server.WebApi | `Controllers/SessionsController.cs` | HybridCache, versioned key, no caching on failure, delete invalidates |
| F1Server.WebApi | `Controllers/TracksController.cs` | `404` for unknown track |
| F1Server.WebApi | `Controllers/LiveSessionController.cs`, `Controllers/LiveSessionDataController.cs` | single read of `LiveSessionData` |
| F1Server.WebApi | `Core/LivePositionsBroadcaster.cs` | sends a cleared snapshot once; XML doc updated |
| F1ServerApp | `app/services/signalr.service.ts`, `app/data/championshipviewdata.ts` | nullable argument type; error counts the track |

## Signatures (for the Dev's skeleton)

- `public long SessionListVersion { get; }` (F1ServerApplicationData)
- `public void InvalidateSessionList()` (F1ServerApplicationData)
- `public void ClearLiveSession()` (F1ServerApplicationData)
- `public SessionsController(ILogger<SessionsController> logger, HybridCache cache, SessionService sessionService, F1ServerApplicationData appData)` — replaces the `IMemoryCache` constructor
- `public virtual async Task<List<SessionViewData>> GetSessionsAsync()` (SessionService; was not virtual)

`GetSessions`, `DeleteSession`, `GetTrack` and `BroadcastAsync` keep their signatures. The HybridCache registration in
`WebHosting.cs` is already real and stays unchanged. Existing files the skeleton rewrites: none beyond the members above.

## Test files

- `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` (new tests; `CreateController` adapted)
- `F1Server.Tests/WebApi/Controllers/FailingSessionService.cs` (new double: a `SessionService` whose `GetSessionsAsync`
  counts its calls and throws for the first given number of them, then delegates to the base)
- `F1Server.Tests/Runtime/PacketProcessorSessionChangeTests.cs` (new)
- `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs` (new tests)
- `F1Server.Tests/Runtime/PacketProcessorTestPackets.cs` (new shared helper: `CreatePacketProcessor(appData)` and
  `GetPacketData(fileName, sessionId, modify)` moved from `PacketProcessorInvalidSessionTests`, so the two classes share
  no duplicated block)
- `F1Server.Tests/Data/F1ServerApplicationDataTests.cs` (new)
- `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs`, `F1Server.Tests/WebApi/Controllers/TracksControllerTests.cs`
- `F1ServerApp/src/app/services/signalr.service.spec.ts`, `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts`,
  `F1ServerApp/src/app/data/championshipviewdata.spec.ts` (new)

Existing test code that calls a changed signature: `SessionsControllerTests.CreateController` (`IMemoryCache` →
`HybridCache` from `new ServiceCollection().AddHybridCache()`, plus an `F1ServerApplicationData`; the `out MemoryCache`
parameter and the `using (cache)` blocks go) — Tester. `TracksControllerGetUnknownTrackReturnsNull` asserts the old
`Ok(null)` — Tester renames and adapts it (AC9). `LivePositionsBroadcasterBroadcastWithoutSnapshotSendsNothingAsync`
keeps its input (no snapshot ever), which the change handles the same.

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/sessions.md` (+45 words): the list shows a finished, removed or deleted session from the next request
  on; after a failed read (*Limits and errors*) the next request reads again; *Related decisions* links 0004.
- `docs/areas/live-session.md` (+80 words): live session data is cleared together with `liveSessionId` (new session,
  invalid removal), `GET api/LiveSessionData` then answers defaults and no `LiveSessionDataUpdated` is sent; the
  message table and *Live positions* say `LivePositionsUpdated` carries `null` once after a clear; the live view's track
  map removes the cars on `null` and keeps the outline; *Related decisions* links 0005.
- `docs/areas/track-shapes.md` (+15 words): *Limits and errors*: unknown `trackId` on `GET api/Tracks/Track/{trackId}`
  answers `404 Not Found`.
- `docs/areas/web-app.md` (+20 words): *Championships*: a track that cannot be loaded is left out of the table.

All four stay far below `AREA_MAX_WORDS` (largest today: `sessions.md`, about 2,200 words).

## Documentation updates

Dev, against the code as built: the four area documents above; `docs/ARCHITECTURE.md`, *Web API & real-time
updates*: the `HybridCache` bullet says the session list uses it under a change counter and links decision 0004,
dropping "No code uses it yet" and the #725 link; *Live positions*: one sentence that a clear is sent as `null`,
linking decision 0005. Tester: `docs/UNIT_TESTS.md (Test doubles +20 words)`, one line for `FailingSessionService`.
Sweep: `README.md`, `web-api.md` (no caching statement about the server's own cache) and `.squad/project.md` need no
change. No changelog exists; the PR carries its release-notes label.

## Architecture check

The `/live` guarantee holds: the `null` message goes to the same group by the same broadcaster, the hub stays without
RPC. Controllers stay thin: the controller keeps only its cache key and invalidation; persistence and multi-database
support are untouched.

## Security considerations

- [x] No limits.
- [x] Exceptions: a session list load failure is logged and answered with an empty page (no exception text in the
  response, as today); `404` for an unknown track carries no exception text.

## Decision records

- `docs/decisions/0004-session-list-cache-keyed-by-a-change-counter.md` (Proposed)
- `docs/decisions/0005-cleared-live-positions-are-sent-as-null.md` (Proposed)

## Out of scope / follow-ups

Proposed issues for the orchestrator:

1. **Live view keeps showing the previous session after its live data was cleared** — body: since #725 the server
   clears the live session data when a new session starts or an invalid session is removed and stops sending
   `LiveSessionDataUpdated`, but an open live view keeps the last data until the next session's data arrives; the
   view should reset (for example on `liveSessionId` `0` from `IsLiveSession`).
2. **A failed invalid-session removal restores the invalid session as live** — body: when `SessionRepository.Remove`
   fails in `PacketProcessor.RemoveInvalidSessionFromDatabase`, `LiveSessionId` is reset and the same `ProcessPacket`
   call sets id and data of the not-removed session again (`PacketProcessor.cs:476-480`); the invalid session stays in
   the database and is not retried.
