# Plan: Track map usability fixes (retry text, keyboard legend, retried hub start)

Source: Issue #707
Tier: standard — three frontend behavior changes (status text during a retry, keyboard focus of the legend, a retried initial hub start); no security control is created, changed or removed.
Security areas touched: none

## Problem / root cause

1. `F1ServerApp/src/app/trackmap/trackmap.component.ts`, `loadShape` (line 128) sets `this.state.set('loading')`
   unconditionally. `handleLivePositions` (lines 108–115) calls it for a retry of a `notLearned` or `failed` outline
   with an unchanged shape key, so the info line switches to "Loading the track map..." for the duration of every
   retry request (every 30 s at most) and back.
2. `trackmap.component.html` line 22: `li.track-legend-entry` has only `(mouseenter)` / `(mouseleave)` and no
   `tabindex`, so the keyboard cannot reach an entry.
3. `F1ServerApp/src/app/services/signalr.service.ts`, `startConnection` (lines 66–74): a rejected
   `hubConnection.start()` is only logged; `withAutomaticReconnect()` acts only on a connection lost after it was
   established (fact 6). A second call of `startConnection` would also build a second connection (line 46).

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `loadShape` always sets the state `'loading'`; a retry happens only for state `notLearned`/`failed` with the same key after `retryDelay` (30 000 ms) | `trackmap.component.ts` lines 25, 108–115, 128 | confirmed |
| 2 | The info text is chosen from `state()` only while `geometry()` is `null`; for an unchanged key the geometry is not reset, and for `notLearned`/`failed` it is already `null` | `trackmap.component.html` lines 1, 33–44; `trackmap.component.ts` lines 121–124, 137–138 | confirmed |
| 3 | Legend entries use mouse events only, no `tabindex`; `hoverLegendEntry(number \| null)` exists | `trackmap.component.html` line 22; `trackmap.component.ts` line 74 | confirmed |
| 4 | `.track-legend-active` is `background-color: rgba(255, 215, 0, 0.25)` plus bold; `#ffd700` is the highlight color of the map ring and the player | `trackmap.component.css` | confirmed |
| 5 | `startConnection` is called once, from `AppComponent.ngOnInit`; nothing calls a stop: `SignalrService` has no stop method, and no code calls `hubConnection.stop()` — the issue's "clear it when the service stops the connection" has no trigger today | a search for `startConnection` and `stop(` over `F1ServerApp/src` (only `app.component.ts` line 29 and `DemoHubConnection.stop`) | confirmed |
| 6 | `@microsoft/signalr` 11.0.0: a failed `start()` returns the `HubConnection` and its `HttpConnection` to `Disconnected`, so `start()` may be called again on the same object; no `onclose` callback fires (`_connectionStarted` stays false); automatic reconnect starts only from `Connected`; handlers registered with `on` (`_methods`) are kept; `stop()` during a pending start makes that start reject | `package/dist/esm/HubConnection.js` lines 104–128, 197–245, 693–735 and `HttpConnection.js` lines 67–75, 221–227 of the registry tarball `signalr-11.0.0.tgz` (version from `package-lock.json` line 2595) | confirmed |
| 7 | The demo's `DemoHubConnection.start()` resolves at once and has `stop()`; `DemoSignalrService` only overrides `createConnection` | `demo/demo-hub-connection.ts` lines 71–88; `demo/demo-signalr.service.ts` | confirmed |
| 8 | Components register hub listeners on the connection after `startConnection` (`addLiveSessionListener`, `addLiveSessionDataListener`), so a retry must reuse the same connection object | `app.component.ts` lines 29–30; `signalr.service.ts` lines 109–131 | confirmed |
| 9 | Frontend tests run in Vitest with jsdom; `vi` is global (used in `trackmap.component.spec.ts`) | `.squad/stack.md` *Frontend*; spec line 85 | confirmed |

## Acceptance criteria

- AC1: A retry of an outline whose state is `notLearned` or `failed` (same track and game version) leaves the info
  text unchanged while the request is pending ("The track map is learned during the first laps of this session." /
  "The track map could not be loaded."); the answer then sets the state as today.
- AC2: The first request for a shape key — a new track or game version, or the first snapshot after a `null` —
  still shows "Loading the track map..." while pending, also when the previous state was `notLearned`.
- AC3: Every legend entry has `tabindex="0"`; focusing an entry highlights its car on the map as hovering does
  (`track-car-active`, ring, `track-legend-active`), and blurring it ends the highlight.
- AC4: When the first `start()` rejects, the service calls `start()` again on the same connection after
  `firstStartRetryDelay` (5 000 ms), and after every further rejection after `startRetryDelay` (15 000 ms), never
  earlier; after the start that succeeds, `hubConnected$` emits `true` and a pending live-positions subscription is
  joined (`SubscribeLivePositions` invoked).
- AC5: A second `startConnection` call — while a retry is pending or after the connection started — creates no second
  connection, calls no extra `start()` and adds no second timer (at most one pending timer at any time).
- AC6: `stopConnection()` clears a pending retry timer and stops the connection; a start that rejects after
  `stopConnection()` schedules no retry.
- AC7: A first `start()` that resolves at once (the demo connection) schedules no timer; the demo build works.
- AC8: `npm run build`, `npm run build:demo` and `npm test -- --watch=false` succeed.

## Tests per criterion

New tests in `signalr.service.spec.ts` live in a new `describe('SignalrService initial start', …)` block using
`vi.useFakeTimers()` (restored with `vi.useRealTimers()` in `afterEach`), `await vi.advanceTimersByTimeAsync(ms)` and
`vi.getTimerCount()`; `console.error` is silenced with `vi.spyOn`. Each test carries the comment
`// Acceptance criterion ACn` as the existing frontend specs do.

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `keeps the not learned text while the outline is requested again`; `keeps the failure text while the outline is requested again` (assert the text and the pending request, then flush and assert the result) | `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC2 | `shows the loading text when the track changes after an outline that is not learned`; existing `loads the outline of the track and draws the cars on track` unchanged | `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC3 | `makes every legend entry focusable`; `highlights the car of a focused legend entry on the map` (dispatch `new FocusEvent('focus')` / `'blur'`) | `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts` |
| AC4 | `retries a failed first start after the first retry delay`; `retries further failed starts after the retry delay`; `joins the live positions after a retried start` | `F1ServerApp/src/app/services/signalr.service.spec.ts` |
| AC5 | `creates one connection when started twice during a pending retry`; `creates one connection when started twice after a successful start` | `F1ServerApp/src/app/services/signalr.service.spec.ts` |
| AC6 | `clears the pending retry when the connection is stopped`; `schedules no retry for a start rejected after the stop` | `F1ServerApp/src/app/services/signalr.service.spec.ts` |
| AC7 | `schedules no retry after a successful first start`; `CI: Build Angular app job runs npm run build:demo` | `F1ServerApp/src/app/services/signalr.service.spec.ts` |
| AC8 | `CI: Build Angular app job (.github/workflows/ci.yml)`; the Dev runs the three commands in step 6 | — |

## Approach

Early draft PR: no

**Track map (`trackmap.component.ts`).** In `loadShape`, move `this.state.set('loading')` into the existing
`if (shapeKey !== this.shapeKey)` block beside `this.geometry.set(null)`. Nothing else changes: a retry keeps
`notLearned`/`failed` until `next`/`error` sets the new state.

**Legend (`trackmap.component.html`, `.css`).** On `li.track-legend-entry` add `tabindex="0"`,
`(focus)="hoverLegendEntry(entry.arrayIndex)"` and `(blur)="hoverLegendEntry(null)"`. In the CSS add, after
`.track-legend-active`:

```css
.track-legend-entry:focus-visible {
  outline: 2px solid #ffd700;
  outline-offset: -2px;
}
```

`:focus-visible` (not `:focus`) so a mouse click shows no outline; the background and bold of `.track-legend-active`
come from the highlight itself. A `mouseleave` of a focused entry ends the highlight as today; focus and hover share
the one `hoveredLegendCar` signal (last event wins).

**Hub start (`signalr.service.ts`).** New members (see *Signatures*) and private state:
`private startRetryTimer?: ReturnType<typeof setTimeout>` and `private isStopped = false`.

- `startConnection`: returns at once when `this.hubConnection !== undefined` (AC5); otherwise builds and wires the
  connection as today and calls the private `startHub(SignalrService.firstStartRetryDelay)`.
- private `startHub(retryDelay: number): void` calls `this.hubConnection.start().then(onStarted, onFailed)` — the
  two-argument form, so an exception in the success path is not taken for a failed start. `onStarted` is today's body
  (log, `hubConnectedSubject.next(true)`, `joinLivePositions()`). `onFailed` logs with `console.error` as today and,
  unless `isStopped`, sets `startRetryTimer = setTimeout(…, retryDelay)` whose callback clears `startRetryTimer` and
  calls `startHub(SignalrService.startRetryDelay)`. The same connection object is restarted (facts 6, 8).
- `stopConnection()`: sets `isStopped`, `clearTimeout(startRetryTimer)`, clears the field, and returns
  `this.hubConnection?.stop() ?? Promise.resolve()`. The service stays stopped: a later `startConnection` is a no-op
  (the connection exists), which suits a root singleton that lives as long as the page.

The demo needs no change: its `start()` resolves at once (fact 7).

## Options considered

- Retry by building a new `HubConnection` per attempt: lost — handlers registered by components on the first
  connection (fact 8) would be gone; restarting the same object is supported (fact 6).
- Rely on `withAutomaticReconnect` (or a custom `IRetryPolicy`): lost — it applies only to a connection that was
  `Connected` (fact 6), never to the initial start.
- No stop method, the retry ends only on success: lost — the issue asks for a defined end of the retry loop and a
  cleared timer; nothing stops the connection today (fact 5), so `stopConnection` is the only place to do so. Cost:
  a public method no production code calls yet.
- Legend: a `<button>` inside each entry instead of `tabindex` on the `li`: lost — it changes the grid layout and
  markup the existing tests select; the issue names `tabindex="0"`.
- `:focus` instead of `:focus-visible`: lost — it also outlines an entry after a mouse click.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1ServerApp | `src/app/trackmap/trackmap.component.ts` | `loadShape`: state `'loading'` only for a new key |
| F1ServerApp | `src/app/trackmap/trackmap.component.html` | `tabindex`, `(focus)`, `(blur)` on legend entries |
| F1ServerApp | `src/app/trackmap/trackmap.component.css` | focus-visible rule |
| F1ServerApp | `src/app/services/signalr.service.ts` | retried start, guard, `stopConnection`, delay constants |

## Signatures (for the Dev's skeleton)

In `SignalrService`:

- `public static readonly firstStartRetryDelay = 5000;`
- `public static readonly startRetryDelay = 15000;`
- `public stopConnection(): Promise<void>`

`startConnection(baseUrl: string): void` keeps its signature. The private `startHub` and the two fields are
described in *Approach*. The template and CSS edits have no API; the skeleton adds none of them, so the Tester's
AC1–AC3 tests fail on the skeleton.

## Test files

- `F1ServerApp/src/app/trackmap/trackmap.component.spec.ts`
- `F1ServerApp/src/app/services/signalr.service.spec.ts`

Existing test code to adapt (Tester): `FakeHubConnection` in `signalr.service.spec.ts` gets a `startCalls` counter, a
configurable result per `start()` call (resolve, or reject leaving `state` `Disconnected`) and a `stop()` that sets
`Disconnected`; `TestSignalrService` counts `createConnection` calls. Existing tests keep a resolving `start()` and
pass unchanged. Existing trackmap tests need no change: none asserts the loading text during a retry.

Files no unit test can cover: `trackmap.component.css` (the rule is not computed in jsdom; the Reviewer checks it
against *Approach*).

## Areas

- `docs/areas/live-session.md` (1 889 words, +60 words), section *Live view in the web app*: the retried initial
  start; the unchanged text during an outline retry; focus highlight of the legend.

## Documentation updates

All by the Dev, once the code is green:

- `docs/areas/live-session.md`:
  - the bullet "When the web app starts, it connects to the hub …": add that a failed first connection attempt is
    repeated after 5 seconds and then every 15 seconds until it succeeds, and that automatic reconnect covers only
    a connection lost after it was established;
  - the bullet "An outline answered with `404 Not Found` …": add that the shown text stays unchanged while the
    repeated request is pending;
  - the bullet "Hovering a row of the time table or an entry of the legend …": the legend entry is also highlighted
    while it has keyboard focus (entries are reachable with Tab).
- `docs/ARCHITECTURE.md` line 340: "(with automatic reconnect)" → "(with automatic reconnect and a retried initial
  start)".
- `README.md` line 13: "Hovering a driver in the legend" → "Hovering or focusing a driver in the legend".
- No changelog file exists; the release-notes label is set on the PR (orchestrator).

## Architecture check

`SignalrService` stays the single hub connection (`ARCHITECTURE.md`, "Reuse `SignalrService` … instead of opening a
second hub connection"); the guard in AC5 strengthens it. The demo replacement through `createConnection` is
unchanged. No guarantee of `.squad/project.md` is touched; no backend change.

## Security considerations

- [x] No limits on parsed input.
- [x] No exception reaches a user-visible message: a failed start is logged to the console only.

The retry adds one connection attempt every 15 s per open page while the backend is down — no load concern.

## Decision records

- none: no decision beyond the obvious fix; the alternatives above are recorded here and in the PR.

## Out of scope / follow-ups

- No retry after automatic reconnect gives up on a once-established connection (`onclose`): the issue covers only
  the initial start.
- A highlight that can stay after an overtake moves the focused entry: the legend re-sorts and Angular's `@for`
  moves the focused `li`, the browser drops its focus and Chromium fires no `blur`. Follow-up issue, linked in the PR.

## Challenge notes

Devil's Advocate, mode plan, issue 707 (`/home/user/F1-Telemetry/specs/issue-707/plan.md`)

The plan holds up against the code. I checked its root-cause claims myself:
- `trackmap.component.ts`: line 128 sets `'loading'` unconditionally, and lines 109–112 gate the retry.
- `trackmap.component.html` line 22: the legend entries react to the mouse only.
- `signalr.service.ts` lines 44–75: `startConnection` builds a new connection on every call, and a failed `start()` is only caught and logged.
- `@microsoft/signalr` 11.0.0, fetched from the registry: in `dist/esm/HubConnection.js` lines 104–128, a failed start returns to `Disconnected` and fires no `onclose`. Lines 197–245 show `stop()` waits for a pending start and makes it reject.
- `demo-hub-connection.ts` lines 71–86: the demo's `start()` resolves at once.
- `ci.yml` lines 229–237 run `npm run build`, `npm run build:demo` and `npm test -- --watch=false`.
- The documentation anchors exist: `ARCHITECTURE.md` line 340, `README.md` line 13, and `live-session.md` lines 97, 114 and 127.

Restarting the same connection object is the right choice, because components register their listeners on it after the start (`signalr.service.ts` lines 109–126).

Objections:

1. minor: moving a focused legend entry can leave a highlight that never ends, and the plan only defers this as "unverified". `TrackMap.createLegend` re-sorts on every snapshot (`utils/trackmap.ts` line 129), and `@for ... track entry.arrayIndex` (`trackmap.component.html` line 21) moves the existing `li` when the order changes. A browser drops focus from a moved element, and Chromium does not fire `blur` when it does. `hoveredLegendCar` (`trackmap.component.ts` line 44) then stays set, and the car stays highlighted after focus is gone. This does not change what gets built, but the out-of-scope note has to be accurate. Instruction: in *Out of scope*, describe the risk as "a highlight that can stay after an overtake moves the focused entry". The orchestrator should open the follow-up issue now and link it in the PR, not wait for the Product Manager to notice it. Under AGENTS.md, a known defect is not left for later without a linked issue.

2. minor: a side effect of the AC1 change is missing from the plan. Today the `'loading'` state blocks `isRetryDue` while a request is pending (line 109). With the change, the state stays `notLearned`/`failed`, so a request still pending after `retryDelay` (30 s) is cancelled and sent again by the next snapshot (lines 110 and 130). This is harmless and arguably better, since `HttpClient` has no timeout, but it is new behavior. Instruction for the Tester: in the AC1 tests, check the unchanged text and the single pending request before 30 s pass, then flush the request. Do not advance the mocked `Date.now` past `retryDelay` while the request is still pending, or the test will meet a second request it did not expect.
