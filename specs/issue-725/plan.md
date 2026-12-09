# Plan: Web API caches failed loads and serves stale live data

Source: Issue #725
Tier: standard — five behavior fixes in the Web API, the packet processing and the web app; no security control is created, changed or removed.
Security areas touched: Anonymous Web API and `/live` hub (a new `null` payload of `LivePositionsUpdated`, a changed status code of `GET api/Tracks/Track/{trackId}`, a cache of the anonymous `GET api/Sessions` bounded to one entry; verbs, CORS and routes unchanged)

## Problem / root cause

The five causes are facts 1 (failed load cached, no invalidation), 4 (HybridCache unused), 6 (`LiveSessionData` never
cleared), 8 (broadcaster skips `null`) and 10 (`Ok(null)` answers `204`) below, with file and line.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The failed list load is cached for 5 minutes; nothing removes the entry on a change | `SessionsController.cs:70-90`: `sessions = []`, catch, unconditional `_cache.Set` | confirmed |
| 2 | The list holds finished sessions only, so a session enters it when it finishes, not when it starts | `SessionService.cs:45` `Where(s => s.Session.DbIsFinished == 1)`; finishing in `SessionRuntimeData.FinishSession` (`:189-191`), called only from `PacketProcessor.cs:428` | confirmed |
| 3 | Sessions leave the list by the delete endpoint and the invalid-session removal; the delete removes the joined `SessionAttributes` first, so a failing delete can still change the list | `SessionService.cs:376-405`, `PacketProcessor.cs:688-719` | confirmed |
| 4 | `HybridCache` is registered and has no consumer; `IMemoryCache` is used only by `SessionsController` | grep `HybridCache`/`IMemoryCache` over `*.cs` | confirmed |
| 5 | Packet processing and web host have separate service providers sharing the `F1ServerApplicationData` instance | `WebHosting.cs:279-281`; `PacketProcessor.cs:62` | confirmed |
| 6 | `LiveSessionData` is never cleared; the tick sends it whenever it is not null, `GET api/LiveSessionData` maps it | grep `LiveSessionData =`: only `PacketProcessor.cs:479`; `LiveSessionController.cs:67-71`; `LiveSessionDataController.cs:56-58` | confirmed |
| 7 | Both live readers read `_appData.LiveSessionData` twice (check, then use), so a clear between the reads sends or maps `null` | `LiveSessionController.cs:67-69`, `LiveSessionDataController.cs:56-58` | confirmed |
| 8 | The broadcaster skips a `null` snapshot | `LivePositionsBroadcaster.cs:81` | confirmed |
| 9 | The web app forwards a received `LivePositionsUpdated` argument unchanged while subscribed; the track map draws no cars for `null` and keeps its outline | `signalr.service.ts:48-54`; `trackmap.component.ts:32-33,89-96` | confirmed |
| 10 | `GetTrack` returns `Ok(null)` for an unknown id; the existing test asserts only a `null` value | `TracksController.cs:75-81`; `TracksControllerTests.cs:117-124` | confirmed |
| 11 | The web app loads `api/tracks/track/{id}` per championship track; its error handler neither counts the track nor resolves, so with a `404` the championship's tracks never finish loading | `championshipviewdata.ts:80-115` (`error: (err) => { console.error(err); }`) | confirmed |
| 12 | HybridCache does not store a value above `MaximumPayloadBytes` (default 1 MiB) and logs it | package XML doc, `HybridCacheOptions.MaximumPayloadBytes` (Microsoft.Extensions.Caching.Hybrid 11.0.1) | confirmed |
| 13 | HybridCache's `GetOrCreateAsync` rethrows a factory exception and stores nothing; a hit of a mutable type returns a deserialized copy with all `SessionViewData` properties | to verify: the Tester's AC1 and AC2 tests (step 5) measure it with the real `HybridCache` from `AddHybridCache()` | unverified |
| 15 | Version-keyed entries are unbounded (no `SizeLimit`; 200 versions of ~1 MiB retained 203 MiB) | Security's measurement, step 3 | confirmed |

## Acceptance criteria

- AC1: A failed load of the session list is not cached: `GET api/Sessions` answers that request with an empty page
  (as documented today), and the next request loads again and returns the finished sessions.
- AC2: `GET api/Sessions` serves the list from `HybridCache` while `F1ServerApplicationData.SessionListVersion` is
  unchanged (one load for two requests) and loads again after `InvalidateSessionList()`, then containing a session
  finished in between; the cache holds one session list entry at a time, whatever the number of invalidations.
- AC3: `SessionService.DeleteSessionAsync` increments `SessionListVersion` once when id and session code match a
  session (in a `finally`, so a failing removal increments too), and not when they match none.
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
| AC2 | `SessionsControllerGetSessionsTwiceLoadsOnce`, `SessionsControllerGetSessionsAfterInvalidationReturnsFinishedSession`, `SessionsControllerGetSessionsAfterInvalidationsHoldsOneEntry` (several `InvalidateSessionList()` + `GetSessions` rounds; the `MemoryCache` resolved from the same `AddHybridCache()` provider has `Count == 1`) | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC3 | `SessionsControllerDeleteSessionInvalidatesSessionList`, `SessionsControllerDeleteSessionWithWrongCodeKeepsSessionListVersion` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC4 | `PacketProcessorProcessPacketFinishedSessionInvalidatesSessionList`, `PacketProcessorProcessPacketInvalidSessionInvalidatesSessionList` | `F1Server.Tests/Runtime/PacketProcessorSessionChangeTests.cs`, `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs` |
| AC5 | check: Reviewer — no `IMemoryCache` in `F1Server.WebApi` (`git grep`); AC1/AC2 tests construct the controller with the HybridCache of `AddHybridCache()` | — |
| AC6 | `F1ServerApplicationDataClearLiveSessionClearsLiveState`, `PacketProcessorProcessPacketInvalidSessionClearsLiveSessionData`, `PacketProcessorProcessPacketNewSessionReplacesLiveSessionData` | `F1Server.Tests/Data/F1ServerApplicationDataTests.cs`, `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs`, `F1Server.Tests/Runtime/PacketProcessorSessionChangeTests.cs` |
| AC7 | `LivePositionsBroadcasterBroadcastClearedSnapshotSendsNullOnceAsync` (existing `...WithoutSnapshotSendsNothingAsync` kept) | `F1Server.Tests/WebApi/LivePositionsBroadcasterTests.cs` |
| AC8 | Vitest `forwards a cleared snapshot as null`; `removes the cars and keeps the outline when the snapshot is cleared` | `F1ServerApp/src/app/services/signalr.service.spec.ts`, `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC9 | `TracksControllerGetUnknownTrackReturnsNotFound` (renamed and adapted from `TracksControllerGetUnknownTrackReturnsNull`) | `F1Server.Tests/WebApi/Controllers/TracksControllerTests.cs` |
| AC10 | Vitest `finishes loading the tracks when a track is not found`, `finishes loading the tracks when a track request fails` | `F1ServerApp/src/app/data/championshipviewdata.spec.ts` |

Vitest specs: *Frontend test*, run by the Tester and in CI, outside the .NET coverage gate.

## Approach

**Session list (AC1–AC5, [decision 0004](../../docs/decisions/0004-session-list-cache-keyed-by-a-change-counter.md)).**
`F1ServerApplicationData` gets a private `long` counter: `SessionListVersion` reads it with `Interlocked.Read`,
`InvalidateSessionList()` increments it with `Interlocked.Increment`. `SessionsController` takes `HybridCache` and
`F1ServerApplicationData` instead of `IMemoryCache`. The cache has **one fixed key** `Sessions`, and its value is a
`SessionListCacheData` holding the `Version` it was loaded under and the `Sessions` (bound: one entry, Security
review). `GetSessions` reads the version **before** loading, calls `GetOrCreateAsync("Sessions", factory)` whose
factory loads under that version; when the returned `Version` is lower than the version read, it loads again and
overwrites the same key with `SetAsync`. Both loads sit inside the existing try/catch: on an exception it logs, sets
the activity error and pages an empty list, and nothing is stored (a stale entry left by a failed reload is reloaded by
the next request). A newer `Version` than the one read is served as it is; a stale overwrite by a slower request costs
one extra reload. Expiration stays the registered 5-minute default. `SessionService` takes `F1ServerApplicationData`
in its constructor (registered in the web host; the one `new SessionService()` is in `SessionsControllerTests`);
`DeleteSessionAsync` calls `InvalidateSessionList()` in a `finally` inside `if (session != null)`, so a request that
matches no session changes nothing. `PacketProcessor`: after `Session.FinishSession()`
(`:428`) it invalidates when `Session.IsFinished` is true (a private helper keeps `ProcessPacketInternal` short); in
`RemoveInvalidSessionFromDatabase` it invalidates inside the `isRemoved` branch beside
`FastestLapPerSessionCache.RemoveSession`. `SessionService.GetSessionsAsync` becomes `virtual` so the test double can
fail it.

**Payload limit (Devil's Advocate note 2).** The Dev checks at which level HybridCache logs
`MaximumPayloadBytesExceeded`; if it is warning or error (logged on every request of a list over the limit), the Dev
sets `MaximumPayloadBytes = 16 MiB` in the `AddHybridCache` options of `WebHosting.cs` (one entry bounds the memory to
that) and `sessions.md` names that value instead of 1 MiB; check: Reviewer reads the option and the level found.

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

1. `HybridCache` (chosen) vs. removing its registration and keeping `IMemoryCache` (the issue offers both); counter in
   the cached value under one key (chosen) vs. removing the entry at each change point, vs. the counter in the key, vs.
   no cache — reasons in decision 0004.
2. `LivePositionsUpdated` with `null` (chosen) vs. a new message `LivePositionsCleared` — decision 0005.
3. Announcing cleared live session data to open live views now — a client-side reset of the live view, a separate
   behavior; split into a follow-up (below).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.Data | `F1ServerApplicationData.cs` | counter, `SessionListVersion`, `InvalidateSessionList`, `ClearLiveSession` |
| F1Server.Service | `Sessions/SessionService.cs` | constructor with `F1ServerApplicationData`; `GetSessionsAsync` virtual; delete of a matched session invalidates |
| F1Server.Service | `Runtime/PacketProcessor.cs` | invalidation after finish and removal; `ClearLiveSession` at both resets |
| F1Server.WebApi | `Controllers/SessionsController.cs` | HybridCache, one key with versioned value, no caching on failure |
| F1Server.WebApi | `Core/SessionListCacheData.cs` (new) | cached value: version and sessions |
| F1Server.WebApi | `Controllers/TracksController.cs` | `404` for unknown track |
| F1Server.WebApi | `Controllers/LiveSessionController.cs`, `Controllers/LiveSessionDataController.cs` | single read of `LiveSessionData` |
| F1Server.WebApi | `Core/LivePositionsBroadcaster.cs` | sends a cleared snapshot once; XML doc updated |
| F1ServerApp | `app/services/signalr.service.ts`, `app/data/championshipviewdata.ts` | nullable argument type; error counts the track |

## Signatures (for the Dev's skeleton)

- `public long SessionListVersion { get; }` (F1ServerApplicationData)
- `public void InvalidateSessionList()` (F1ServerApplicationData)
- `public void ClearLiveSession()` (F1ServerApplicationData)
- `public SessionService(F1ServerApplicationData appData)` (new; SessionService had only the implicit constructor)
- `public sealed class SessionListCacheData` (F1Server.WebApi/Core) with `public long Version { get; set; }` and `public List<SessionViewData> Sessions { get; set; } = [];` (settable for HybridCache's JSON round trip)
- `public SessionsController(ILogger<SessionsController> logger, HybridCache cache, SessionService sessionService, F1ServerApplicationData appData)` — replaces the `IMemoryCache` constructor
- `public virtual async Task<List<SessionViewData>> GetSessionsAsync()` (SessionService; was not virtual)

`GetSessions`, `DeleteSession`, `GetTrack` and `BroadcastAsync` keep their signatures. The HybridCache registration in
`WebHosting.cs` is already real and stays unchanged. Existing files the skeleton rewrites: none beyond the members above.

## Test files

- `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` (new tests; `CreateController` adapted)
- `F1Server.Tests/WebApi/Controllers/FailingSessionService.cs` (new double: a `SessionService` built with the test's
  `F1ServerApplicationData`, whose `GetSessionsAsync` counts its calls and throws for the first given number of them,
  then delegates to the base)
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
`HybridCache` from `new ServiceCollection().AddHybridCache()` with the provider kept for AC2's entry count, plus an
`F1ServerApplicationData` passed to the controller and to `new SessionService(appData)`; the `out MemoryCache`
parameter and the `using (cache)` blocks go) — Tester. `TracksControllerGetUnknownTrackReturnsNull` asserts the old
`Ok(null)` — Tester renames and adapts it (AC9). `LivePositionsBroadcasterBroadcastWithoutSnapshotSendsNothingAsync`
keeps its input (no snapshot ever), which the change handles the same.

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/sessions.md` (+70 words): the list shows a finished, removed or deleted session from the next request
  on; after a failed read (*Limits and errors*) the next request reads again; *Limits and errors*: a list larger than
  the cache's payload limit (1 MiB of JSON by default, a few thousand sessions at about 200 bytes each; or the raised
  value, *Payload limit*) is not cached and is read on every request; *Related decisions* links 0004.
- `docs/areas/live-session.md` (+80 words): live session data is cleared together with `liveSessionId` (new session,
  invalid removal), `GET api/LiveSessionData` then answers defaults and no `LiveSessionDataUpdated` is sent; the
  message table and *Live positions* say `LivePositionsUpdated` carries `null` once after a clear; the live view's track
  map removes the cars on `null` and keeps the outline; *Related decisions* links 0005.
- `docs/areas/track-shapes.md` (+15 words): *Limits and errors*: unknown `trackId` on `GET api/Tracks/Track/{trackId}`
  answers `404 Not Found`.
- `docs/areas/web-app.md` (+20 words): *Championships*: a track that cannot be loaded is left out of the table.

All four stay far below `AREA_MAX_WORDS`.

## Documentation updates

Dev, against the code as built: the four area documents above; `docs/ARCHITECTURE.md`, *Web API & real-time
updates*: the `HybridCache` bullet says the session list uses it as one entry carrying the change counter it was loaded under
and links decision 0004,
dropping "No code uses it yet" and the #725 link; *Live positions*: one sentence that a clear is sent as `null`,
linking decision 0005. Tester: `docs/UNIT_TESTS.md (Test doubles +20 words)`, one line for `FailingSessionService`.
Sweep: `README.md`, `web-api.md` and `.squad/project.md` need no change. No changelog exists; the PR carries its release-notes label.

## Architecture check

The `/live` guarantee holds: the `null` message goes to the same group by the same broadcaster, the hub stays without
RPC. Controllers stay thin: the controller keeps only its cache handling, the invalidation sits in the service and the packet processing; persistence and multi-database
support are untouched.

## Security considerations

- [x] Limits: the session list cache holds **one** entry (fixed key `Sessions`), whatever the number of invalidations,
  so its memory is bounded by one list (at most `MaximumPayloadBytes`, *Payload limit*); an anonymous delete that
  matches no session does not invalidate it. Pinned by AC2's entry-count test and AC3.
- [x] Exceptions: a session list load failure is logged and answered with an empty page (no exception text in the
  response, as today); `404` for an unknown track carries no exception text.

## Challenge

- Minor 1 (counter per process, L2 reads an older list): accepted — decision 0004 *Consequences* states that the
  counter is per process and starts at 0, so a distributed L2 cache needs a version unique per process or start.
- Minor 2 (payload limit): accepted — `sessions.md` states the limit (*Areas*), and the Dev checks the log level and
  raises `MaximumPayloadBytes` when it logs at warning or error (*Approach*, *Payload limit*).

## Security review

- Blocking (version-keyed entries grow without limit under an anonymous DELETE/GET loop): accepted as proposed — one
  fixed key `Sessions` whose value `SessionListCacheData` carries the version; an older version is reloaded and
  overwritten with `SetAsync`, a failed load stores nothing (*Approach*, *Signatures*). AC2 now pins one entry
  (`MemoryCache.Count == 1` after several invalidation rounds); fact 15 records the measurement; decision 0004 updated.
- Counter only on a match: accepted — the increment moves into `SessionService.DeleteSessionAsync` inside
  `if (session != null)` with a `finally`; AC3 drops the no-match case and asserts the version stays unchanged for it.
- *Security considerations* states the bound.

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
