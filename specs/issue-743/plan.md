# Plan: Live view keeps showing the previous session after its live data was cleared

Source: Issue #743
Tier: standard — the web app's live view changes what it shows when the server clears the live session data (a behavior change, no security control).
Security areas touched: none

## Problem / root cause

The server clears the live session id and data together (`F1Server.Data/F1ServerApplicationData.cs:114-119`, called
from `F1Server.Service/Runtime/PacketProcessor.cs:805` and `:848`) and from then on sends only `IsLiveSession` with
`liveSessionId` `0` (`F1Server.WebApi/Controllers/LiveSessionController.cs:60-73`). The live view
(`F1ServerApp/src/app/livesession/livesession.component.ts`) changes its content only in
`handleLiveSessionDataUpdated` (lines 106-127), fed by `LiveSessionDataUpdated` and its first
`GET api/LiveSessionData` (lines 41-54); it never looks at `IsLiveSession`, so the last data stays on screen.

Related defect found on the way: `loadSessionDetails` (lines 130-148) writes its answer into whatever
`this.liveSession` is when it arrives, without checking the session it was requested for.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | A new session start and the removal of an invalid session clear `LiveSessionId` (to 0) and `LiveSessionData` (to null) together | `PacketProcessor.cs:805-806`, `:848-849` call `ClearLiveSession` (`F1ServerApplicationData.cs:114-119`) | confirmed |
| 2 | `LiveSessionId` and `LiveSessionData` are only ever set together, once the session is stored (`DbId != 0`); so id `0` means no live data, apart from one tick in which the polling reads the id before the processor sets both | `PacketProcessor.cs:615-618`; grep for `LiveSessionData =` / `LiveSessionId =` finds no other assignment (`SessionHistoryProcessor.cs:64` sets a context property) | confirmed |
| 3 | Every polling tick sends `IsLiveSession(isLiveSession, liveSessionId)`; `LiveSessionDataUpdated` only while data exists, after `IsLiveSession` on the same connection | `LiveSessionController.cs:60-73` | confirmed |
| 4 | At a session end only `IsLiveSession` becomes false; id and data stay until the next session starts | `PacketProcessor.cs:653-659`; `docs/areas/live-session.md` lines 41-44 | confirmed |
| 5 | Issue: an open live view keeps the last data until the next session's data arrives | `livesession.component.ts:41-54, 106-127`: no other path changes `liveSession` or `timeTable` | confirmed |
| 6 | `SignalrService.liveSessionId$` emits on every received `IsLiveSession`, repeated values included, and holds `0` before the first one | `signalr.service.ts:14,19,129-138` (`BehaviorSubject.next` without `distinctUntilChanged`) | confirmed |
| 7 | A session-details answer arriving after a reset would put the previous session's headline back | `livesession.component.ts:134-140` writes into the current `this.liveSession` | confirmed |
| 8 | The demo build always reports the recording's session id (`1`), never `0`, so the demo view never resets | `F1ServerApp/src/app/demo/demo-hub-connection.ts:156`, `src/demo-data/live/recording.json` (`"sessionDbId":1`) | confirmed |
| 9 | The spec's `FakeSignalrService` has no `liveSessionId$` and drops the data listener | `livesession.component.spec.ts:14-37` | confirmed |
| 10 | The track map is already emptied on a clear by the `null` positions message | decision 0005; `docs/areas/live-session.md` line 121 | confirmed |

## Acceptance criteria

- AC1: While the live view shows a stored session (`liveSession.sessionDbId > 0`), an emission of `0` by
  `SignalrService.liveSessionId$` (an `IsLiveSession` message with `liveSessionId` `0`) resets the view: the time
  table has no rows, `liveSession` holds the values of a new `LiveSessionViewData` (session id `0`, empty game
  version, track, formula and session type of the session details, empty weather, fastest lap and time left), and no
  car is highlighted (`highlightedCar` `null`, also when a row was hovered).
- AC2: A session-details answer (`GET api/sessions/session/{id}`) requested for the previous session and answered
  after the reset leaves the view as AC1 describes.
- AC3: After the reset, live session data of the next session arriving by `LiveSessionDataUpdated` is shown (its rows
  in the time table) and requests that session's details once.
- AC4: An emission of a non-zero id — the shown session's own id, as after the session ended — leaves the shown data
  and time table unchanged.
- AC5: The view listens to `liveSessionId$` while it is shown and stops when it is destroyed.

## Tests per criterion

All tests are Vitest cases in the existing `describe('LiveSessionComponent')`, named `'ACn: …'` as
`showsession.component.spec.ts` does. AC3 and AC4 pass on the current code (nothing resets) and are deferred to the
Tester's coverage pass in step 6.

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | AC1: resets the shown session when the live session id becomes 0; AC1: ends the highlight of a hovered row when the view resets | F1ServerApp/src/app/livesession/livesession.component.spec.ts |
| AC2 | AC2: ignores session details of the previous session that arrive after the reset | F1ServerApp/src/app/livesession/livesession.component.spec.ts |
| AC3 | AC3: shows the next session after the reset | F1ServerApp/src/app/livesession/livesession.component.spec.ts |
| AC4 | AC4: keeps the shown session for a non-zero live session id | F1ServerApp/src/app/livesession/livesession.component.spec.ts |
| AC5 | AC5: stops listening to the live session id when destroyed | F1ServerApp/src/app/livesession/livesession.component.spec.ts |

## Approach

In `LiveSessionComponent` only; the hub contract, `SignalrService` and the server stay unchanged.

- `ngOnInit` subscribes to `liveSessionService.liveSessionId$` and keeps the `Subscription` in a private field;
  `ngOnDestroy` unsubscribes it next to `removeLiveSessionDataListener`.
- The handler resets the view when the id is `0` and `this.liveSession.sessionDbId > 0`; any other emission changes
  nothing. Reacting to every emission (not only to a change) puts a view right within one tick when its first
  `GET api/LiveSessionData` answered data that was cleared before the answer arrived (fact 6). The condition on the
  shown id keeps the repeated ticks of a cleared state and the `BehaviorSubject`'s initial `0` from doing anything.
- The reset (one private method): `this.liveSession = new LiveSessionViewData(this.http, this.serviceUrl)`,
  `this.timeTable = []`, `this.highlightedCar = null` (a removed row fires no `mouseleave`), then
  `changeDetector.markForCheck()`. A new object, not a cleared one, also leaves late telemetry and championship
  answers of `setSessionApiData` writing into the discarded object.
- `loadSessionDetails` applies its answer only while `this.liveSession.sessionDbId === sessionDbId` (the argument),
  which drops the late answer of AC2 and of any earlier session.
- Layout: no new output; after a reset the view looks as it does when opened before its first data arrives.

Test doubles: the Tester extends the spec's `FakeSignalrService` with `liveSessionId$` (a `BehaviorSubject<number>`
starting at `0`, as the real service) and keeps the callback `addLiveSessionDataListener` receives so a test can push
`LiveSessionDataUpdated`; the shared `liveSessionData` fixture keeps `dbId: 0` for the existing test, the new tests
use a copy with a stored id.

Verification: *Frontend test* and *Frontend build* from `.squad/stack.md` (Dev in step 6, Tester for its tests);
*Frontend demo build* by the Dev, since the demo compiles the same component. No .NET file changes.

Early draft PR: no

## Options considered

1. **The live view resets on `liveSessionId` `0` (chosen)** — the issue's suggestion; no contract or server change,
   self-correcting because the id is repeated every second; relies on facts 1 and 2.
2. **`LiveSessionDataUpdated` with `null` once after the clear**, like decision 0005 — lost: changes the hub contract
   for every client, needs "sent once" state in the polling callback, and a view that misses that one message stays
   stale.
3. **`LiveSessionDataUpdated` with default values every tick while no data exists** — lost: the headline from the
   session details still stays, a contentless payload goes out every second, and it reverses #725's documented rule.
4. **Reset on `isLiveSession` `false`** — lost: false also follows a session's end, after which the data stays on
   purpose (fact 4).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1ServerApp` | `src/app/livesession/livesession.component.ts` | subscription to `liveSessionId$`, private reset, session-details guard |
| `F1ServerApp` | `src/app/livesession/livesession.component.spec.ts` | fake extended, AC tests (Tester) |

## Signatures (for the Dev's skeleton)

The change adds no member a test or another type calls: the subscription field, the id handler and the reset method
are private and described in *Approach*, so there is no skeleton (step 4 skipped) and the tests drive the component
through `liveSessionId$`, the data listener and `HttpTestingController`.

## Test files

- `F1ServerApp/src/app/livesession/livesession.component.spec.ts`

Existing test code that calls a changed signature: none; the existing test keeps passing once the Tester adds
`liveSessionId$` to `FakeSignalrService` in step 5 (without it `ngOnInit` would fail after the implementation).

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/live-session.md` (+60 words): under *Live view in the web app*, a bullet after the one on
  `GET api/LiveSessionData` (line 104-108): when `IsLiveSession` reports `liveSessionId` `0` while the view shows a
  stored session, it clears everything it shows (headline, weather, temperatures, fastest lap, remaining time, time
  table, highlight), as when it opens, drops a session-details answer still pending, and shows the next session once
  its data arrives, linking decision 0027; under *Related decisions* a line for 0027. Document at about 1950 words.

## Documentation updates

- `docs/areas/live-session.md` — as *Areas* says (Dev, after the code is green).
- `README.md`, `docs/ARCHITECTURE.md`, `.squad/project.md`: none (swept: no statement on the live view's content;
  the hub contract and the guarantee of broadcasting to every client are unchanged). No changelog file exists.

## Architecture check

Frontend only: UI state stays in the feature component and the existing SignalR service is reused (`AGENTS.md`,
*Common change patterns*). The `/live` hub, its messages and the broadcast guarantee in `.squad/project.md` are
untouched.

## Security considerations

- [x] No limits: no parsed input changes.
- [x] No exception reaches a user-visible message; the existing error notifications stay as they are.

## Decision records

- `docs/decisions/0027-the-live-view-resets-on-live-session-id-0.md` (Proposed)

## Out of scope / follow-ups

- The track map's own clearing (decision 0005) and any change of the hub contract.

## Challenge notes

Devil's Advocate, plan mode, issue #743 (`/home/user/F1-Telemetry/specs/issue-743/plan.md`)

The plan holds up. The fix is right: reset on `liveSessionId` `0` when the shown `sessionDbId` is greater than 0, plus the guard on the session-details answer. I checked these claims in the code and they hold:
- Facts 1, 3, 4 and 6: `F1ServerApplicationData.cs:114-119`, `PacketProcessor.cs:615-618, 653-659, 773-808, 816-857`, `LiveSessionController.cs:58-73`, `signalr.service.ts:14,129-138`.
- The only caller of `addLiveSessionListener` is `app.component.ts:30`.
- A new `LiveSessionViewData` sends no requests: the `SessionViewData` constructor only stores the client and URL (`sessionviewdata.ts:57-61`).
- Decision 0027 already exists.

There are two minor objections.

**1. minor: at a session start the view almost never sees id `0`.** Fact 2 says id `0` is visible "apart from one tick", which overstates it. The tests and the area text should not rely on it. Why minor: the fix still covers the case that stays stale indefinitely; only the stated reasoning and one test are missing.
- The clear and the new id are set while one Session packet is processed:
  - `PacketProcessor.cs:547` `CheckNewSession` calls `ClearLiveSession`.
  - `:551` and `:592` then run `SessionProcessor.Process` on the same packet.
  - That stores the row (`SessionProcessor.cs:335`) and creates `CurrentSession` with its `DbId` (`:236-238`, called at `:596`).
  - `PacketProcessor.cs:615-618` then sets `LiveSessionId` and `LiveSessionData` to the new session.
- So id `0` lasts only as long as one database insert. The 1-second polling (`TimerManager.cs:13,18`) normally reports old id X and then new id Y directly.
- What actually stays stale is the removal of an invalid session: on success `Session` becomes null (`PacketProcessor.cs:794`), so nothing sets the id again.
- Instruction for Tester and Dev: keep AC1–AC5. Also add a test for the guard's second purpose that the plan names ("and of any earlier session"): show session X, leave X's `GET api/sessions/session/{X}` pending, push data of Y through the data listener with no `0` emission, then answer X's request. Assert that the headline does not show X's details and that Y's details request is applied.
- Instruction for the Dev: in `docs/areas/live-session.md` and decision 0027, describe the reset as triggered by id `0`. Do not present it as what a new session start normally causes.

**2. minor: AC1 is ambiguous.** It says "empty game version, track, formula and session type of the session details", which can be read as "the values from the session details". Why minor: the Tester can follow the intent without a plan change.
- Instruction for the Tester: assert the defaults of a new object. In `livesessionviewdata.ts:9-30`: `sessionDbId` `0`, `weatherCondition`, `fastestLap`, `fastestLapDriver` and `sessionTimeLeft` all `""`. In `sessionviewdata.ts:35-39`: `gameVersion`, `track`, `formulaType` and `sessionType` all `""`. Also `timeTable` has length 0 and `highlightedCar` is `null`.
