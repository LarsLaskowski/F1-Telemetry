# Plan: Web app pages misbehave on filters, direct links and session types

Source: Issue #731 (also fixes #760)
Tier: standard — four behavior fixes in the Angular app (filter, routes, tracks switch and link, classification columns) that create, change or remove no security control.
Security areas touched: none

## Problem / root cause

Checked against `main` c1c4301 (#765 on `origin/main` touches no web app file).

1. **Sessions filter:** `applyFilter` sets `dataSource.filter` (`sessions.component.ts:88-93`), but the table is bound to
   the plain array `sessions` (`sessions.component.html:16`), so nothing is filtered. The default predicate of
   `MatTableDataSource` would also match every field of the row object, `baseUrl` and `httpClient` included.
2. **Dialog routes:** `app.module.ts:11-13,16` route `cartelemetry`, `showsession`, `deletesession`,
   `createchampionship`; each component injects `MAT_DIALOG_DATA` (and two `MatDialogRef`), which only
   `MatDialog.open` provides, so a direct address fails. No link leads there. No wildcard route exists, so an unknown
   address leaves the outlet empty.
3. **Track sessions page unlinked:** only its own *Back* link and the route mention it.
4. **Tracks switch:** `trackSessionToggled` (`tracks.component.ts:90-101`) reloads only when switched on; `loadTracks`
   keeps a track when `hasSession == onlyTracksWithSessions` (`:60-61`), so off shows only tracks without sessions.
   `loadTracks` clears the set and adds asynchronously: two quick reloads add both answers (duplicate cards), and
   fastest-lap and shape requests run for filtered-out tracks too (`TrackViewData.setTrackApiData`).
5. **Classification columns:** `showsession.component.ts:103-114` and `lastsession.component.ts:138-149` give race
   columns to every type `>= 10`, so time trial (13) and sprint shootouts (14-18) get them; `isRaceSession`
   (`showsession :205-210`, `lastsession :246-251`) shows the position arrow for them too.
6. **Negative reference differences:** already fixed by #761 (`calculatetimes.ts:51-84`, test
   `calculatetimes.spec.ts`); no work.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Table bound to `sessions`, filter set on `dataSource` | `sessions.component.html:16`, `sessions.component.ts:92` | confirmed |
| 2 | Four routes need dialog data; nothing navigates to them | `app.module.ts`; constructors `showsession:45`, `deletesession:51`, `cartelemetry:80`, `createchampionship:37`; grep for the paths and `router.navigate` finds no caller | confirmed |
| 3 | Dialogs are opened with static imports, so removing the routes keeps them | `sessions.component.ts:12-14,207,247,257`, `championships.component.ts:7,130` | confirmed |
| 4 | Track sessions page linked from nowhere | grep `tracksessionsview` in `src/`: only the route | confirmed |
| 5 | `trackId` of the track list is the database id that `SessionsOfTrack` filters on | `TrackService.GetTracksAsync` (`TrackId = obj.Id`), `SessionService.GetSessionsOfTrackAsync` (`s.TrackId == trackId`) | confirmed |
| 6 | Switch off neither reloads nor shows all tracks | `tracks.component.ts:60-61,94-99` | confirmed |
| 7 | Types: 0 unknown, 1-4 practice, 5-9 qualifying, 10-12 race, 13 time trial, 14-18 sprint shootout, 100 sprint | `data/enums.ts:20-42` | confirmed |
| 8 | Negative differences formatted wrongly | `calculatetimes.ts:55-64` signs then formats the absolute value; test since #761, so the defect is fixed | refuted |
| 9 | #760 is the `deletesession` item of this issue | issue #760 body | confirmed |

## Acceptance criteria

- AC1: The routes `showsession`, `deletesession`, `cartelemetry` and `createchampionship` do not exist; the last route
  is a wildcard that redirects every address matching no page (these four included) to Home (`''`). Every other route
  stays.
- AC2: `sessionMatchesFilter` is true when the filter is empty, or when the trimmed, lower-cased filter is contained in
  the lower-cased game version, formula, track, session type or fastest-lap driver of the session; text found only in
  other fields (the base URL, `http`, the session id) matches nothing.
- AC3: On the Sessions page the table shows only the loaded page's rows that match the filter; loading another page
  applies the same filter to the new rows; an emptied filter shows every row of the page.
- AC4: On the Tracks page, switching *Tracks with sessions* off reloads and shows every track, on reloads and shows
  only tracks with sessions; a reload from *With reference time* keeps that selection.
- AC5: A reload cancels a pending track request of the previous load, shows each track of the latest answer once, and
  requests fastest laps and shapes only for the tracks it shows.
- AC6: The card of a track with sessions shows its `<n> Sessions` line as a link to `/tracksessionsview` with the
  query parameters `trackId` (database id) and `trackName`; a card of a track without sessions has no such link.
- AC7: `matchClassificationKind` returns Practice for 0-4, 13 and any unlisted value, Qualifying for 5-9 and 14-18,
  Race for 10-12 and 100.
- AC8: The session details dialog and the Last session page take their columns and the position arrow from AC7: time
  trial gets the practice columns, sprint shootouts the qualifying columns, race and sprint the race columns; the arrow
  shows only for Race.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `AC1: has no route for a dialog`, `AC1: redirects an address without a page to Home` | `F1ServerApp/src/app/app.module.spec.ts` |
| AC2 | `AC2: matches the shown fields case-insensitively`, `AC2: matches every session with an empty filter`, `AC2: does not match the base URL or the session id` | `F1ServerApp/src/app/sessions/session-filter.spec.ts` |
| AC3 | `AC3: shows only the matching rows of the page`, `AC3: keeps the filter on the next page`, `AC3: shows every row once the filter is emptied` | `F1ServerApp/src/app/sessions/sessions.component.spec.ts` |
| AC4 | `AC4: shows every track with the switch off`, `AC4: shows only tracks with sessions with the switch on`, `AC4: keeps the selection when reference time is switched` | `F1ServerApp/src/app/tracks/tracks.component.spec.ts` |
| AC5 | `AC5: cancels the pending load and shows each track once`, `AC5: loads laps and shapes only for shown tracks` | `F1ServerApp/src/app/tracks/tracks.component.spec.ts` |
| AC6 | `AC6: links a track with sessions to its sessions page`, `AC6: does not link a track without sessions` | `F1ServerApp/src/app/tracks/tracks.component.spec.ts` |
| AC7 | `AC7: maps every session type to its classification kind` (table over 0-18, 100 and an unlisted value) | `F1ServerApp/src/app/data/enums.spec.ts` |
| AC8 | `AC8: shows practice columns for a time trial`, `AC8: shows qualifying columns for a sprint shootout`, `AC8: shows race columns and the arrow for a sprint` | `F1ServerApp/src/app/showsession/showsession.component.spec.ts`, `F1ServerApp/src/app/lastsession/lastsession.component.spec.ts` |

## Approach

- **Routes** (`app.module.ts`): delete the four entries, append `{ path: '**', redirectTo: '' }`. AC1's tests read the
  exported `routes` (no Home rendering needed).
- **Filter:** new `sessions/session-filter.ts` with the pure `sessionMatchesFilter`. `SessionsComponent` types
  `dataSource` as `MatTableDataSource<SessionViewDataEx>`, sets its `filterPredicate` to the function in the constructor,
  assigns each loaded page to `dataSource.data` (the filter string stays on the source, so AC3's next page is filtered),
  and the table binds `[dataSource]="dataSource"`. The field `sessions` and the never-true `@if (!sessions)` block go.
  No `dataSource.paginator`: paging stays on the server.
- **Tracks:** `loadTracks` unsubscribes a held previous subscription, filters the API items first (`onlyTracksWithSessions
  == false || hasSession`), builds `TrackViewData` only for the kept ones and assigns a new `Set` on the answer;
  `trackSessionToggled` always reloads (keeping its reset of *With reference time* when switched on);
  `ngOnDestroy` unsubscribes.
- **Link layout:** in the card subtitle, the line `{{ track.sessions }} Sessions` becomes
  `<a [routerLink]="['/tracksessionsview']" [queryParams]="{ trackId: track.trackId, trackName: track.trackName }">`
  around the same text when `track.hasSession`, plain text otherwise; `RouterLink` joins the component's imports.
- **Classification:** one shared helper in `data/enums.ts`; both components switch over its result for
  `displayedColumns` and use `=== ClassificationKind.Race` in `isRaceSession`. Their column lists stay as they are.
- The .NET *Coverage gate* does not measure the app; the Tester covers every changed branch with Vitest. Frontend
  gates: *Frontend build*, *Frontend test* (`.squad/stack.md`, *Frontend*).

Early draft PR: no

## Options considered

- Dialog routes: support direct links per dialog; remove the routes without a wildcard — both lost, see
  [0017](../../docs/decisions/0017-dialogs-have-no-address-of-their-own.md).
- Filter: a server-side search parameter on `GET api/sessions` — lost on scope (endpoint, cache key, three providers,
  demo), see [0018](../../docs/decisions/0018-session-filter-searches-the-loaded-page.md); follow-up issue below.
- Tracks and classification: one option each — the defect names the fix.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1ServerApp | `app.module.ts` | routes removed, wildcard added |
| F1ServerApp | `sessions/session-filter.ts` (new), `sessions.component.ts/.html` | filter |
| F1ServerApp | `tracks/tracks.component.ts/.html` | switch, reload, link |
| F1ServerApp | `data/enums.ts`, `showsession.component.ts`, `lastsession.component.ts` | classification kind |

## Signatures (for the Dev's skeleton)

- `export enum ClassificationKind { Practice = 0, Qualifying = 1, Race = 2 }` in `data/enums.ts`
- `export function matchClassificationKind(sessionType: SessionType): ClassificationKind` in `data/enums.ts`
- `export function sessionMatchesFilter(session: SessionViewDataEx, filter: string): boolean` in `sessions/session-filter.ts`
- `dataSource: MatTableDataSource<SessionViewDataEx>` in `SessionsComponent` (was untyped)
- `ngOnDestroy(): void` in `TracksComponent` (implements `OnDestroy`)
- Deleted: the field `sessions` of `SessionsComponent`.

The route changes and the template link hold no API; the skeleton holds none of them for real.

## Test files

New: `F1ServerApp/src/app/app.module.spec.ts`, `sessions/session-filter.spec.ts`, `sessions/sessions.component.spec.ts`,
`tracks/tracks.component.spec.ts`, `data/enums.spec.ts`, `showsession/showsession.component.spec.ts`,
`lastsession/lastsession.component.spec.ts` (all under `F1ServerApp/src/app/`).

Existing test code that calls a changed signature: none (`calculatetimes.spec.ts`, `deletesession.component.spec.ts`
and `createchampionship.component.spec.ts` build the components without routes).

Files no unit test can cover: none.

## Areas

- `docs/areas/web-app.md` (2097 words, +130 words): *Navigation and frame* (dialogs have no address; an address
  without a page opens Home), *Sessions* (filter bullet per AC2/AC3), *Session classification* (practice row adds time
  trial, qualifying row adds sprint shootouts, arrow for race and sprint only), *Tracks* (switch off shows every track
  and both switches reload; the sessions link), *Track sessions* (opened from that link), *Related decisions* (0017,
  0018).

## Documentation updates

- `docs/areas/web-app.md` — as *Areas*, Dev, after the code is green.
- `docs/ARCHITECTURE.md` — none: the sweep found no list of routes or dialogs (*Frontend architecture* names only
  `app.module.ts` as the routes' home); README and `F1ServerApp/README.md` name none of the four addresses.
- No changelog in the PR template.

## Architecture check

Frontend bootstrap unchanged (lazy `loadComponent` routes, hash location); multi-database, packet flow and observability
untouched. No guarantee of `.squad/project.md` is weakened.

## Security considerations

- [x] No limits.
- [x] Exceptions reaching a user: none new; the pages keep their existing error messages.

## Decision records

- `docs/decisions/0017-dialogs-have-no-address-of-their-own.md` (Proposed)
- `docs/decisions/0018-session-filter-searches-the-loaded-page.md` (Proposed)

## Out of scope / follow-ups

Proposed issues (the orchestrator creates them):

- **"Search sessions across all pages"** — body: The Sessions filter matches only the loaded page (0018). Add a search
  parameter to `GET api/sessions` (all three providers, the cache key of 0004, the demo interceptor) and use it from
  the filter.
- **"Track sessions page requests NaN without trackId"** — body: `#/tracksessionsview` without `trackId` requests
  `api/sessions/sessionsoftrack/NaN` (`tracksessions.component.ts:39,43`). Show an empty list without a request when
  `trackId` is not a positive integer.

## Challenge notes

Devil's Advocate, plan mode, issue #731 (/home/user/F1-Telemetry/specs/issue-731/plan.md, records /home/user/F1-Telemetry/docs/decisions/0017-dialogs-have-no-address-of-their-own.md and 0018-session-filter-searches-the-loaded-page.md)

The plan holds up apart from one minor gap in the filter. I found no major objection.

**Claims I checked in the code (all confirmed):**
- **Sessions filter.** `sessions.component.html:16` binds `[dataSource]="sessions"`, while `sessions.component.ts:92` sets `this.dataSource.filter`. `dataSource` is untyped `new MatTableDataSource()` and is never given data.
- **Dialog routes.** `app.module.ts:11-13,16` hold the four dialog routes, and there is no wildcard route. A grep of `src/app` for `routerLink` and `navigate` finds no caller of any of the four. The dialogs are opened by class in `sessions.component.ts:207,247,257`.
- **Session details as a page.** 0017 says the session details already open as `#/lastsession?session=<id>`. That is true: `lastsession.component.ts:48-56` reads the `session` query parameter.
- **Wildcard redirect is safe.** The page-reload code in `home.component.ts:154-161` and `nav-menu.component.ts:90-95` only re-navigates to the current URL, so a `**` redirect does not interfere with it.
- **Track sessions page.** `tracksessionsview` is linked only by its own Back link (`tracksessions.component.html:3`).
- **Tracks switch.**
  - `tracks.component.ts:94-99` reloads only when the switch is turned on.
  - `:60-61` keeps a track only when `hasSession == onlyTracksWithSessions`.
  - `:49` clears the set before the request is answered, so two quick reloads can show the same track twice.
  - `trackviewdata.ts:46-59` starts the shape and fastest-lap requests for every track, including filtered-out ones.
- **Classification columns.**
  - `showsession.component.ts:103,107,209` compares against `SessionType.Race` and `SessionType.Qualifying1`.
  - `lastsession.component.ts:138,142,250` compares against the literals 10, 5 and `> 9`.
  - The enum values in `data/enums.ts:20-42` match the plan's AC7 table.
  - No other component has column sets or an `isRaceSession` check (grep for `raceColumns` and `isRace`), so there is no missed sibling path.
- **Negative differences already fixed by #761.** Confirmed. PR #761 was merged on 2026-12-10 and its commit af37999 changed `F1ServerApp/src/app/utils/calculatetimes.ts` (+2) and `calculatetimes.spec.ts` (+14). `matchTimeDiffOutput` (`calculatetimes.ts:51-84`) sets the sign and then formats `Math.abs`. Leaving this item out is correct. One small slip: the plan's file is under `utils/`, not `data/`.
- **#760 is the same defect as the `deletesession` item.** Confirmed: #760 is open and its body names the `#/deletesession` route.

**Alternatives considered:** `FastestLapSessionType` (`enums.ts:77`) already has Practice, Qualifying and Race values. The server groups those types differently, though: `FastestLapService.cs:37-56` puts no shootouts in Qualifying and no sprint in Race. A separate `ClassificationKind` avoids mixing up the two meanings, so I raise no objection. Scope and tier (standard) fit the issue.

**Objections**

1. **minor: the filter is not re-applied when the fastest-lap driver arrives later.** AC2 includes the fastest-lap driver among the fields the filter matches. That value is loaded per row after the page arrives: `sessions.component.ts` calls `session.loadFastestTimes(...)` after building each row, and `sessionviewdataex.ts:33-42` sets `fastestLapDriver` in the HTTP callback. `MatTableDataSource` filters only when `data` or `filter` changes. So when a filter is active and another page loads (AC3), every row is checked while `fastestLapDriver` is still `""`. A row that matches only by driver is hidden and stays hidden until the user types again. That is the reason this is minor and not major.
   - Instruction for the Dev: when a row's fastest times finish loading and `dataSource.filter` is not empty, run the filter again (for example, assign `dataSource.data = dataSource.data` in the `loadFastestTimes` callback).
   - Instruction for the Tester: add an AC3 case where the filter text matches only a driver name, and answer the fastest-lap request after the page request. The row must show once the driver is known.
