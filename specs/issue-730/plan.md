# Plan: Championships assign sessions to the wrong tracks and championship

Source: Issue #730
Tier: standard — behavior of the championship endpoints and pages changes (validation, assignment rule, answers); no security control is created, changed or removed.
Security areas touched: Anonymous Web API (`ChampionshipController` POST actions: input validation and answers of `CreateChampionship` and `AddToChampionship`)
Plan size: eight checklist items of the issue plus #759 and the create transaction, across service, controller and four web app files, give 15 criteria with their tests; splitting them would leave one area document edited by three PRs in a row.

## Problem / root cause

Every item of the issue is confirmed by reading; the causes, with file and line, are the rows of *Verified facts*
(dialog and page: 1–6; create service and app hang: 7–9; assignment: 10–12; sprint rule, issue #759: 21; difficulty:
13). Found on the way: the create writes the championship and each track separately (row 22), and
`GetChampionshipsAsync` orders by game version only (`ChampionshipService.cs:67`), so seasons of one game version come
in no defined order.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Madrid is `42` in the game and seed; the dialog sends `37` | `TrackSeedConfiguration.cs:384`, `PacketToSessionData.cs:274`, dialog `:72` | confirmed |
| 2 | The game has no separate Steyr track number; the dialog sends `17` twice | `PacketToSessionData.cs:236-275` (only `17` Austria), dialog `:59`, `:71` | confirmed |
| 3 | `track-order.ts` holds dialog map keys; `sortTracks` compares them with `trackNumber` from `api/tracks/track/{id}` (game number, `TrackService.cs:84`) | `track-order.ts:6-12`, `championships.component.ts:159-167` | confirmed |
| 4 | Unmatched tracks are dropped when at least one matched | `championships.component.ts:169-172` | confirmed |
| 5 | Ticks of another game version are sent | dialog `:202-208` iterates `tracks`; `checkIsCreateable` counts `gameTracks` (`:174`) | confirmed |
| 6 | The API returns no mode; the name leaves it out | `ChampionshipViewData.cs`, `championshipviewdata.ts:33` | confirmed |
| 7 | Count checked before unknown numbers are skipped; duplicates accepted; insert failure ignored | `ChampionshipService.cs:269-273`, `:517-545` | confirmed |
| 8 | `tracks` is `null` without tracks; the app hangs on `null` and on `[]` | `ChampionshipService.cs:484-488`, `ChampionshipViewData.cs` (no initializer), `championshipviewdata.ts:47-84` | confirmed |
| 9 | `mode` is not validated | `ChampionshipService.cs:287`, `:299` | confirmed |
| 10 | Nothing writes `IsFinished`; lookups are unordered | grep `DbIsFinished`/`IsFinished`: reads at `:122`, `:249` only | confirmed |
| 11 | F1 26 sessions have formula `13`; F1 code elsewhere treats `0` and `13` as F1 | `Formula.cs:61`, `FastestLapService.cs:138-139` | confirmed |
| 12 | `AddToChampionship` checks neither formula nor type; misleading 404 | `ChampionshipService.cs:242-254`, `:584-598`, controller `:182-188` | confirmed |
| 13 | Stored sessions carry an AI difficulty; the page shows `raceDifficulty` when `> 0` | `SessionEntity.cs:81`, `championships.component.html:69-71` | confirmed |
| 14 | Enums serialize as numbers (no `JsonStringEnumConverter`) | grep over `F1Server.WebApi`, `F1Server` | confirmed |
| 15 | The shared sprint rule and its loader are on the base: `SprintRaceDetector.MarkSprintRaces` and the private `SessionService.LoadFinishedSessionsOfTrackAsync` (finished sessions of the track and game version, joined with their attributes) | `SprintRaceDetector.cs`, `SessionService.cs:141-146`, `:650-671` | confirmed |
| 19 | `RepositoryFactory.ExecuteInTransactionAsync` runs an operation in one transaction inside the retry strategy and clears the change tracker before each attempt; the in-memory provider ignores transactions | `TransactionRunner.cs`, `RepositoryFactory.cs:208-213`, `F1ServerDbContext.cs:499-500` | confirmed |
| 20 | Test sessions of `ControllerTestData.AddSession` get attributes, so the joined loader sees them | `ControllerTestData.cs`, private `AddSession` | confirmed |
| 16 | The existing championship controller tests each use their own game version | `ChampionshipControllerTests.cs:326-490` (`AddGameVersion(3782…3795)`) | confirmed |
| 17 | The demo's `championship.json` is `[]`; no demo data change | `F1ServerApp/src/demo-data/api/championship.json` | confirmed |
| 21 | `AdjustSessionTypeAsync` (used by `AddToChampionship` and `IsSessionInChampionshipActive`) keeps a shootout-only copy over all stored sessions | `ChampionshipService.cs:192`, `:252`, `:624-643` | confirmed |
| 22 | The championship row and each track are saved separately; a failed track insert is ignored | `ChampionshipService.cs:305-310`, `:533-538` | confirmed |
| 18 | With the EF in-memory provider an unordered `FirstOrDefaultAsync` returns the first inserted championship, so the AC8 tests fail on the current code | to verify: the Tester, step 5 (the AC8 tests must fail before the fix) | unverified |

## Acceptance criteria

- AC1: The create dialog lists each track of a calendar once, keyed and sent by its game track number: Madrid is sent
  as `42`, there is no "Austria (Steyr)" entry, and every calendar of `track-order.ts` holds game track numbers (the
  2021 calendar lists Austria `17` once).
- AC2: Creating sends exactly the ticked tracks of the chosen game version's calendar, in calendar order; a track
  ticked under another game version is not sent.
- AC3: The Championships page orders a championship's tracks by the calendar of its game year, matching game track
  numbers (2026: Zandvoort `26`, Las Vegas `31`, Madrid `42` at their calendar positions); a track not in the calendar
  follows the calendar tracks in stored order and is never dropped; without a calendar the stored order stays.
- AC4: `GET api/Championship` returns `mode` (`0`, `1`, `2`) per championship; the app names it
  `<game version name> - <mode name> - Season <number>` with the mode names `Career`, `My team`, `Solo championship`,
  and `<game version name> - Season <number>` for any other mode value.
- AC5: `CreateChampionship` answers `400` with `Invalid championship data. GameVersionId must name a stored game
  version, mode must be 0, 1 or 2, and tracks must hold 6 to 64 different known track numbers.` when `tracks` is
  missing, `gameVersionId` is not greater than `0` or names no stored game version, `mode` is not `0`, `1` or `2`,
  `tracks` has fewer than 6 or more than 64 entries, a number appears twice, or a number names no stored track;
  nothing is stored. The check stops at the first unknown number and logs only that one.
- AC6: A valid request stores the championship with exactly the requested tracks, in request order.
- AC7: `GET api/Championship` returns `tracks: []` for a championship without tracks; the app's championship finishes
  loading with an empty track list when `tracks` is empty or missing.
- AC8: Of the championships of a game version not marked finished, the one with the highest id is the running one:
  `IsActiveChampionship` returns it and `AddToChampionship` assigns to it; a championship marked finished never.
- AC9: A session counts for a championship only with formula `0` (F1 modern) or `13` (F1 26) and a type that has a
  slot: `IsActiveChampionship` returns the id for both formulas and `0` otherwise; `AddToChampionship` answers `400`
  with `Only qualifying, sprint shootout, sprint and race sessions of F1 cars can be added to a championship!` for any
  other session, and stores nothing.
- AC10: `AddToChampionship` answers `404` with `No running championship for the game version of the session!` when no
  championship runs for the session's game version, and `404` with `Track is not part of the championship!` only when
  the running championship lacks the session's track.
- AC11: `GET api/Championship` fills `qualifyingDifficulty`, `sprintQualifyingDifficulty`, `sprintDifficulty` and
  `raceDifficulty` with the stored AI difficulty of the session in that slot, `0` for an empty slot.
- AC12: `GET api/Championship` orders by game version id, then by championship id.
- AC13: `AddToChampionship` and `IsSessionInChampionshipActive` decide whether a race is a sprint by the rule of the
  session endpoints (`docs/areas/sessions.md`, record 0013): a race followed by a race 2 with no race between them goes
  to the sprint slot, and a sprint shootout that was never finished does not make a race a sprint.
- AC15: When a race 2 is assigned while the track's race slot holds a race that the shared rule, with the race 2 now
  among the finished sessions, labels sprint, that race moves to the sprint slot and the race 2 takes the race slot, in
  the same write; afterwards `IsSessionInChampionshipActive` answers `true` for both.
- AC14: The championship and all its tracks are written in one transaction (`ExecuteInTransactionAsync`); when a write
  fails nothing is kept and the answer is `500` with `false`.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `AC1: sends Madrid as track 42`, `AC1: offers Austria once in the 2021 calendar`; `AC1: holds game track numbers in every calendar` | `F1ServerApp/src/app/championships/createchampionship.component.spec.ts`; `F1ServerApp/src/app/data/track-order.spec.ts` |
| AC2 | `AC2: sends only the ticked tracks of the chosen game version in calendar order` | `F1ServerApp/src/app/championships/createchampionship.component.spec.ts` |
| AC3 | `AC3: orders tracks above 20 by the calendar`, `AC3: keeps tracks outside the calendar after the calendar tracks`, `AC3: keeps the stored order without a calendar`; `AC3: keeps the API order when track responses arrive in reverse order` | `F1ServerApp/src/app/data/track-order.spec.ts`; `F1ServerApp/src/app/data/championshipviewdata.spec.ts` |
| AC4 | `ChampionshipControllerGetReturnsModeOfChampionship`; `AC4: names the championship with its mode`, `AC4: leaves out an unknown mode` | `ChampionshipControllerTests.cs`; `championshipviewdata.spec.ts` |
| AC5 | `ChampionshipServiceCreateChampionshipWithUndefinedModeReturnsInvalidData`, `ChampionshipServiceCreateChampionshipWithDuplicateTrackReturnsInvalidData`, `ChampionshipServiceCreateChampionshipWithTooManyTracksReturnsInvalidData` (65 entries); `ChampionshipServiceCreateChampionshipWithUnknownTracksLogsFirstUnknownOnly` (two unknown numbers, `TypedRecordingLogger<ChampionshipService>` records one `UnknownTrackNumber`); `ChampionshipControllerCreateChampionshipWithUnknownTrackReturnsBadRequest`, `ChampionshipControllerCreateChampionshipWithUnknownGameVersionReturnsBadRequest` (both assert the text and that no championship is stored) | `ChampionshipServiceTests.cs`; `ChampionshipControllerTests.cs` |
| AC6 | `ChampionshipControllerCreateChampionshipStoresTracksInRequestOrder` | `ChampionshipControllerTests.cs` |
| AC7 | `ChampionshipControllerGetReturnsEmptyTracksWithoutTracks`; `AC7: finishes loading without tracks`, `AC7: finishes loading when tracks are missing` | `ChampionshipControllerTests.cs`; `championshipviewdata.spec.ts` |
| AC8 | `ChampionshipControllerIsActiveChampionshipReturnsNewestRunningChampionship`, `ChampionshipControllerAddToChampionshipAssignsToNewestRunningChampionship`, `ChampionshipControllerIsActiveChampionshipIgnoresFinishedChampionship` | `ChampionshipControllerTests.cs` |
| AC9 | `ChampionshipControllerIsActiveChampionshipForF126SessionReturnsChampionshipId`, `ChampionshipControllerIsActiveChampionshipForF2SessionReturnsZero`, `ChampionshipControllerAddToChampionshipForF2SessionReturnsBadRequest`, `ChampionshipControllerAddToChampionshipForPracticeSessionReturnsBadRequest` | `ChampionshipControllerTests.cs` |
| AC10 | `ChampionshipControllerAddToChampionshipWithoutRunningChampionshipReturnsNotFound`, `ChampionshipControllerAddToChampionshipForTrackOutsideChampionshipReturnsNotFound` (both assert the text) | `ChampionshipControllerTests.cs` |
| AC11 | `ChampionshipControllerGetReturnsAiDifficultyOfSlotSessions` (four slot sessions with four different AI difficulties, each field asserted against its own session), `ChampionshipControllerGetReturnsZeroDifficultyForEmptySlots` | `ChampionshipControllerTests.cs` |
| AC12 | `ChampionshipControllerGetOrdersSeasonsOfOneGameVersionById` | `ChampionshipControllerTests.cs` |
| AC13 | `ChampionshipControllerAddToChampionshipAssignsRaceBeforeRace2AsSprint`, `ChampionshipControllerAddToChampionshipIgnoresUnfinishedSprintShootout`, `ChampionshipControllerIsSessionInChampionshipActiveReturnsTrueForSprintBeforeRace2` | `ChampionshipControllerTests.cs` |
| AC15 | `ChampionshipControllerAddToChampionshipMovesRaceToSprintSlotWhenRace2Follows` (race 1 added, then race 2: race 1 in the sprint slot, race 2 in the race slot), `ChampionshipControllerIsSessionInChampionshipActiveReturnsTrueForBothRacesAfterRace2` | `ChampionshipControllerTests.cs` |
| AC14 | check: the Reviewer confirms that every write of the create runs inside the one `ExecuteInTransactionAsync` operation (the in-memory provider ignores transactions; the success path is AC6's test, `TransactionRunner` itself is tested by `TransactionRunnerTests`) | `ChampionshipControllerTests.cs` |

The C# tests carry `[TestCategory("ACn")]`; the Vitest titles start with the id. Every new test of AC8, AC9, AC13 and
AC15 uses its own `AddGameVersion(...)` number, unused elsewhere (the existing ones use 3781–3795; the in-memory
database is shared and the sprint rule groups by track and game version). AC12's test is deferred if it
cannot fail on the in-memory provider (insertion order).

## Approach

Backend, `ChampionshipService` (all private helpers static, in *Private methods*):

- `IsCreateDataValid(ChampionshipCreateData? data)`: not null, `Tracks` not null, `GameVersionId > 0`,
  `Enum.IsDefined((ChampionshipMode)data.Mode)`, at least `MinimumTrackCount` and at most `MaximumTrackCount` (new
  constant, `64`) entries, no duplicate number. Checked before any database access, so the duplicate set is bounded.
- `LoadTrackIdsAsync(RepositoryFactory dbFactory, List<long> trackNumbers)`: reads number and id of **all** stored
  tracks (one query; the table holds the seeded tracks only, decision 0009) into a dictionary (`TryAdd`, first wins),
  returns the ids in request order, or `null` at the **first** unknown number, which alone is logged with
  `UnknownTrackNumber`. No `IN` list is built from the request.
- `CreateChampionshipAsync`: `IsCreateDataValid` → game version exists (`GameVersionRepository`, `AnyAsync`) →
  `LoadTrackIdsAsync` → `InvalidData` on any failure, before anything is written. Then one
  `dbFactory.ExecuteInTransactionAsync` operation (record 0012's pattern): it counts the seasons, creates a **new**
  `ChampionshipEntity` (inside the operation, so a retry after the change tracker is cleared never re-inserts an entity
  that already carries an id), adds it and its tracks in request order, and returns `false` on the first failed add;
  `false` → `NotCreated` (500). `AddTracksToChampionshipAsync` takes the resolved ids and returns that `bool`.
- `FindRunningChampionshipAsync(RepositoryFactory dbFactory, long gameVersionId)`: `DbIsFinished == 0`,
  `OrderByDescending(c => c.Id)`, first; used by both lookups (record 0015).
- `IsSessionEligible(SessionBaseData session)`: `IsSessionTypeValid` and formula `F1Modern` or `F12026`; used by both
  lookups. `GetActiveChampionshipIdAsync` projects `SessionBaseData` like the others.
- `AddSessionToChampionshipAsync` order: invalid id → not found → `SessionNotEligible` → `NoRunningChampionship` →
  sprint adjustment → `TrackNotInChampionship` → store. `SaveSessionToChampionshipAsync` takes a non-null
  championship.
- `AdjustSessionTypeAsync` (closes #759): for a race, builds a `SessionViewData` (`SessionDbId`, `SessionType`,
  `TrackId`, `GameVersionId`), loads the finished sessions with `SessionService.LoadFinishedSessionsOfTrackAsync` (made
  `internal`, Signatures; the shared home, no copy), calls `SprintRaceDetector.MarkSprintRaces([view], finished)` and
  copies the type back. The shootout-only query goes. Whatever #758 later bounds in `SprintRaceDetector` applies here
  unchanged.
- `MoveSprintRaceAsync(RepositoryFactory dbFactory, SessionBaseData session, ChampionshipTrackEntity championshipTrack)`
  (AC15), called by `SaveSessionToChampionshipAsync` before the slot is set: only for a `Race2` while the race slot
  holds another session of type `Race`; that race is labelled with the same loader and `MarkSprintRaces` (the race 2
  is finished, so it is among the finished sessions), and when it comes out `Sprint` its id goes to `SprintSessionId`.
  The following `RefreshAsync` writes both slots at once. A race 2 that is not finished moves nothing.
- `GetChampionshipsAsync`: `.ThenBy(c => c.Id)`; `Mode` filled; session ids collected once and passed to
  `LoadGridPositionsAsync` and a new `LoadDifficultiesAsync(RepositoryFactory dbFactory, List<long> sessionIds)`
  (`Dictionary<long, int>`, `SessionEntity.AiDifficulty`, record 0016); `LoadTracks` takes both dictionaries.
- `ChampionshipViewData.Tracks` gets the initializer `= []`.

`ChampionshipController.AddToChampionship`: `SessionNotEligible` → `BadRequest(SessionNotEligibleMessage)`,
`NoRunningChampionship` → `NotFound(NoRunningChampionshipMessage)`, `TrackNotInChampionship` → the existing text; the
default arm stays the existing 404. `InvalidChampionshipDataMessage` gets AC5's text. Activity status `Ok` for every
result but `InvalidSession`, as now.

Web app:

- `track-order.ts`: values become game track numbers (map key → number: 21→25, 22→26, 23→27, 24→28, 25→29, 26→30,
  27→31, 28→32, 30→42; 2021 loses `29`); comment corrected. New `sortByTrackOrder` (Signatures): calendar tracks in
  calendar order, then the others in their given order.
- `createchampionship.component.ts`: `tracks` keyed by game track number, Steyr removed, Madrid `42`; `TrackData`
  loses `mapIndex`; the checkbox passes `gameTrack.index`; `createChampionship` pushes the selected entries of
  `gameTracks` (calendar order). Label layout: `{{gameTrack.name}} (Game index: {{gameTrack.index}})`.
- `championships.component.ts`: `sortTracks` assigns `sortByTrackOrder(championship.tracks, year)`.
- `championshipviewdata.ts`: `loadTracksInternal` writes each response to the index of its entry in
  `championshipData.tracks` and drops the empty places of failed tracks before `resolve()`, so the API order survives
  any completion order (the input of `sortByTrackOrder`). The mode name from a module constant; `loadTracks` resolves at once with `tracks = []`
  and `isTracksLoaded = true` when `championshipData.tracks` is empty or missing.

Early draft PR: no

## Options considered

- Running championship and difficulty: see records 0015 (four options) and 0016 (two).
- **App track numbers: the server returns each calendar** — the server knows no calendars; a larger contract change
  for the same result. Lost to fixing the app's numbers.
- **Skip unknown or duplicate numbers and check the count afterwards** — the request still differs from what is
  stored without telling the caller; the dialog sends only known numbers anyway. Lost to rejecting the request (AC5).
- **Clear all ticks when the game version changes** — also fixes AC2, but loses ticks when switching back; sending
  only the chosen calendar's ticks is the smaller change.
- **Leave the sprint rule to #759** — `SprintRaceDetector` is now on the base (fact 15), the change is one method, and
  the issue's item and #759 name the same defect; leaving it would keep two rules for one label. Lost: this PR closes
  #759.
- **Bound the rule to one weekend here (#758)** — the bound belongs to the shared rule of every session endpoint and
  needs its own design (between two races, or a time window); doing it here would change `docs/areas/sessions.md`'s rule
  in a championship PR. Lost: #758 stays open, and the championship follows it through the shared rule.
- **Keep the transaction as a follow-up** — `ExecuteInTransactionAsync` is now on the base (fact 19) and the wrap is
  a few lines in the method this change rewrites anyway. Lost: AC14.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Championships/ChampionshipService.cs`, `ChampionshipSessionResult.cs` | validation, transaction, running rule, eligibility, sprint rule, difficulty, order |
| `F1Server.Service` | `Sessions/SessionService.cs` | `LoadFinishedSessionsOfTrackAsync` becomes `internal` |
| `F1Server.Data` | `ViewData/ChampionshipViewData.cs` | `Mode`, `Tracks` initializer |
| `F1Server.WebApi` | `Controllers/ChampionshipController.cs` | messages, result mapping |
| `F1ServerApp` | `data/track-order.ts`, `data/trackdata.ts`, `data/championshipdata_api.ts`, `data/championshipviewdata.ts`, `championships/championships.component.ts`, `championships/createchampionship.component.ts` and `.html` | as *Approach* |

## Signatures (for the Dev's skeleton)

- `ChampionshipSessionResult`, appended after `NotAdded`: `NoRunningChampionship`, `SessionNotEligible`.
- `ChampionshipViewData`: `public ChampionshipMode Mode { get; set; }`.
- `track-order.ts`: `export function sortByTrackOrder<T extends { trackNumber: number }>(tracks: readonly T[], gameVersionYear: number): T[]`.
- `ChampionshipViewApiData`: `mode: number;`.
- `TrackData`: `constructor(idx: number, name: string)`; `TrackData.mapIndex` is removed.
- `SessionService`: `internal static async Task<List<SessionViewData>> LoadFinishedSessionsOfTrackAsync(IQueryable<SessionEntity> sessionQuery, IQueryable<SessionAttributesEntity> attrQuery, SessionViewData session)` (was `private`; body unchanged).

No public C# method signature changes. The rest is private (*Approach*).

## Test files

`F1Server.Tests/WebApi/Controllers/ChampionshipControllerTests.cs`, `F1Server.Tests/Championships/ChampionshipServiceTests.cs`,
`F1ServerApp/src/app/data/track-order.spec.ts` (new), `F1ServerApp/src/app/data/championshipviewdata.spec.ts`,
`F1ServerApp/src/app/championships/createchampionship.component.spec.ts` (new). The Tester adds the helpers it needs to
`ControllerTestData.cs` (a session with formula and AI difficulty, a finished championship); it already has
`AddChampionshipTrack` with all four slots. Where the Tester's hook refuses a `*.spec.ts` path (issue #762), the
orchestrator copies the file in.

Existing call sites: none of a changed signature. `TrackData`'s constructor is called only in the dialog (Dev).
Existing tests keep their inputs valid (fact 16; their track numbers are created by `AddTracks`);
`ChampionshipControllerAddToChampionshipAssignsSprintSession` uses a finished sprint shootout, which the shared rule
still counts (fact 20), so it stays unchanged.

Files no unit test can cover: none.

## Areas

- `docs/areas/championships-statistics.md` (1332 words on the base, `+290 words`): running championship (newest not
  finished, record 0015); creation rules and AC5's text, nothing stored on rejection, the championship and its tracks
  stored together or not at all (`500` `false`); eligibility (formula `0` and `13`, types with a slot); the new
  `AddToChampionship` answers; the cap of 64 tracks; a race moving to the sprint slot when its race 2 is assigned
  (AC15); "the sprint race of a sprint weekend" in *Assigning a session* becomes a link to the
  sessions' sprint rule in `docs/areas/sessions.md` (not restated); `mode`, the order, `tracks` `[]`, the four
  difficulty fields (record 0016); *Related decisions* ("None recorded yet") lists 0013, 0015 and 0016. #729's
  deletion line stays.
- `docs/areas/sessions.md`: the sentence "The list, `Session/{id}` and `SessionsOfTrack/{trackId}` apply this one
  rule." also names the championship assignment (`+5 words`).
- `docs/areas/web-app.md` (1986 words on the base, `+80 words`): Championships page — name with mode, calendar order with other tracks after,
  difficulty column, a championship without tracks shows an empty table; dialog — track name and game number, only the
  chosen calendar's ticks are sent, in calendar order.

## Documentation updates

- The two area documents above (Dev, after the code is green). No `README.md`, `ARCHITECTURE.md` or
  `.squad/project.md` change: no guarantee, flow, endpoint or security area changes (the `ChampionshipController`
  POST line stays true). No changelog file exists; the release-notes label is the orchestrator's.

## Architecture check

No schema change (the `IsFinished` column exists), so no migration; repository access through `RepositoryFactory`;
the controller stays thin. No guarantee of `.squad/project.md` is touched.

## Security considerations

- [x] Limit: at most 64 track entries, counted on the deserialized list (after decoding); beyond it `InvalidData`
  before any database access. Unknown numbers stop the check at the first, so one request logs at most one warning.
- [x] No exception text reaches the user: the answers are the fixed texts of AC5, AC9 and AC10.

## Decision records

- `docs/decisions/0015-the-newest-running-championship-receives-sessions.md` (Proposed)
- `docs/decisions/0016-championship-difficulty-is-the-sessions-ai-difficulty.md` (Proposed)

The sprint rule and the transaction follow the accepted records 0013 and 0012 and need no record of their own.
Record 0013 is unreleased (`git tag --contains af37999` prints nothing) and was edited in place in this plan step: its
*Decision* now names the championship assignment, and its consequence about the championship's own copy is resolved
(#758 stays named). No Dev or Tester work on the records.

## Out of scope / follow-ups

- The weekend bound of the sprint rule (issue item 7's "same weekend"): issue #758, through the shared rule. The PR
  closes #730 and #759 and names #758 as still open for that part.
- A finish action for championships: a feature, not planned (record 0015).

## Challenge

- **Major 1 (race 1 added before race 2 lands in the race slot and is overwritten)** — accepted, option (a): AC15 and
  `MoveSprintRaceAsync` move the race to the sprint slot when its race 2 is assigned, in the same write; the tests add
  race 1 first. Option (b) would document a lost sprint result for the order the app's button invites.
- **Major 2 (the app holds tracks in HTTP completion order)** — accepted: `loadTracksInternal` keeps the API order by
  index (*Approach*), with a reverse-order test under AC3.
- **Minor 3 (AC11 needs four distinct difficulties)** — accepted: the AC11 test gives each slot session its own AI
  difficulty and asserts each field; the Tester extends the `ControllerTestData` session helper with an AI difficulty.
- **Minor 4 (own game versions)** — accepted: the note under *Tests per criterion*.

## Security review

- **Fix-now note (log flood from unknown track numbers)** — taken: `LoadTrackIdsAsync` stops at the first unknown
  number and logs only it (AC5, test with `TypedRecordingLogger`).
- **Optional cap on the track list** — taken, at `64` entries (no calendar has more than 24; 37 tracks are stored),
  checked in `IsCreateDataValid` before the database and the duplicate set; the AC5 text now names the range ("6 to 64").
