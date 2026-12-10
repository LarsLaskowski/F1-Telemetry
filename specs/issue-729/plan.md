# Plan: Session endpoints return inconsistent data and deletion is unusable

Source: Issue #729
Tier: security — kept because routing never lowers a tier Security raised; by its scope alone the change would be
`standard`: the session code stays unpublished (Product Manager, answer C) and its check is unchanged, so no security
control is created, changed or removed — the delete only becomes atomic and empties championship slots.
Security areas touched: Anonymous Web API and `/live` hub — `SessionsController` DELETE changes what it deletes
(championship slots) and runs in one transaction

## Problem / root cause

1. **Delete in the app.** `deletesession.component.html:9` is `<input type="number">`, `deletesession.component.ts:69`
   types the code as `number` and `:85` concatenates that number into the URL: codes above 2^53 change. (No endpoint
   returns the code of a stored session; it stays so, record 0011.) On `false`, `next` (`:87-93`) only resets `isDeleting`;
   `complete` closes only when deleted, so the dialog stays open silently.
2. **Partial delete.** `SessionService.DeleteSessionAsync` (`SessionService.cs:401-439`) removes telemetry, laps and
   participants, each `RemoveRangeAsync` saving its tracked deletions on its own (`SaveChangesAsync`, no transaction), then the session row, which a
   `ChampionshipTracks` slot references with `NoAction` (`ChampionshipTrackEntity.cs:83-106`).
3. **Labelling.** `GetSessionsOfTrackAsync` (`:186-196`) sets neither `GameVersionId` nor `TrackId` and labels
   nothing; `GetSessionAsync` (`:141`) calls `AdjustSessionTypeAsync` (`:631-651`), which applies only the shootout
   rule, over all sessions, and to **every** session type (no `Race` check: a qualifying or race 2 after a shootout
   becomes `Sprint`); the list (`:388`, `:562-623`) applies both rules over finished sessions.
4. **Underflow.** `FastestLapService.cs:236` `fastestLap.LapTime - trackData.LapReferenceTime`, both `uint`, into
   `uint DiffReference`; `FastestLapPerSessionCache.cs:298-302` `reference - lap` in `uint`, then `ss\.fff`, which
   also drops any sign. `CalculateTimes.matchTimeDiffOutput` (`calculatetimes.ts:51-82`) formats a negative value
   with `Math.floor` of the negative number (`"-" + "-2"` …).
5. **Time table.** `GetSessionTimeTableAsync` (`:288-344`) sets none of `SessionTimeTableViewData.FastestSector1..3`,
   `FastestSector1..3Driver`, `FastestLap`, `FastestLapDriver` nor `DriverViewData.StartingGridPosition`,
   `FinishPosition`, `FastestSector1..3`, `FastestLapTime`, `TotalRaceTime`; `TimeTable` follows participant order.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The session code is `ulong` | `SessionEntity.cs:30`; route `ulong sessionCode` `SessionsController.cs:309` | confirmed |
| 2 | The dialog sends a JS number and stays open silently on `false` | `deletesession.component.html:9`, `.ts:69,85-108` | confirmed |
| 3 | Only the running session's code is public today; no endpoint returns the code of a stored session | `LiveSessionDataController.cs:88` `SessionGameId`; `docs/areas/live-session.md:49`; `grep` of `F1Server.Data/ViewData` | confirmed |
| 3a | The service allows every origin, method and header | `WebHosting.cs:302-305`; `docs/areas/web-api.md:49` | confirmed |
| 4 | A championship slot blocks the session row's delete on a relational provider | `NoAction` FKs in `F1ServerDbContextModelSnapshot.cs:6685-6703` (MSSQL); each step commits alone: `RemoveRangeAsync` tracks the deletions and calls `SaveChangesAsync` (`RepositoryBase{TQueryable,TEntity}.cs:592-607`; only the sync `RemoveRange` uses `ExecuteDelete`), no transaction; read from the schema, not run | confirmed |
| 5 | Championship results are derived at read time, no points per session | `ChampionshipService.cs:440-500`; `ChampionshipPointsEntity` has no session key | confirmed |
| 6 | No endpoint unassigns a session or deletes a championship | `ChampionshipController.cs` actions: GET, `CreateChampionship`, `IsActiveChampionship`, `IsSessionInChampionshipActive`, `AddToChampionship` | confirmed |
| 7 | `RepositoryFactory.BeginTransaction()` is unused and fails in production: all three providers enable a retrying execution strategy, which rejects a user transaction begun outside it; the tests' InMemory provider has no strategy and ignores transactions | `F1ServerDbContext.cs:375,428,485` `EnableRetryOnFailure()`; `RepositoryFactory.cs:207-210`; `F1ServerDbContext.cs:500`; Security measured the `InvalidOperationException` on SQL Server | confirmed |
| 7a | Tracked `ChampionshipTrackEntity` rows auto-include their four sessions | `F1ServerDbContext.cs:615-618` | confirmed |
| 7b | A retrying strategy double can be plugged into a hand-built InMemory `F1ServerDbContext` (`ReplaceService<IExecutionStrategyFactory, …>`, constructor `F1ServerDbContext(DbContextOptions<F1ServerDbContext>)` at `:72`) | to verify: the Tester builds it for AC5 in step 5; if the InMemory provider refuses the replacement, the Tester reports it and the Lead decides | unverified |
| 8 | Final classification and session attributes go with participant and session by DB cascade | snapshot `:6726-6729`, `:6791-6794` | confirmed |
| 9 | `SessionsOfTrack` returns `gameVersionId`/`trackId` `0` in real output | `F1ServerApp/src/demo-data/api/sessions/sessionsoftrack/11.json` | confirmed |
| 10 | The human reference differences wrap in real output | demo `fastestlapdataofsession/1.json`: lap 116641, reference 100331 → `"30.986"` = (2^32 − 16310) mod 60000 ms | confirmed |
| 11 | `LoadSessionTimeTable` and `DriverViewData` are used by no app code and no other server code | `grep` over `F1ServerApp/src` and `*.cs` | confirmed |
| 13 | Championship assignment has its own shootout-only copy of the rule | `ChampionshipService.cs:624-643`; related defect, follow-up | confirmed |

## Acceptance criteria

- AC1: `SessionsOfTrack/{trackId}` items fill `gameVersionId` and `trackId`. No session endpoint returns the session
  code.
- AC2: The delete dialog shows no session code; its input is a text input; *Delete* is enabled only while the trimmed
  input is 1–20 digits and no delete runs; the request is `api/sessions/deletesession/<sessionId>/<trimmed input>`
  with the input as typed, never converted to a number (codes above 2^53 arrive unchanged).
- AC3: On `false` the dialog stays open and shows `The session was not deleted. Check the session code and try again.`
  until the next attempt; on `true` it closes with `true`; an HTTP error keeps today's `Failed to delete session.`
- AC4: Deleting a session that a championship slot holds returns `true`, removes the session and its data and leaves
  every slot that held it empty; other slots keep their sessions.
- AC5: Every step of a delete (telemetry, laps, participants, slots, session) runs inside the context's execution
  strategy, in one transaction begun inside it, that is
  committed only when all succeeded; otherwise it is rolled back and the result is `false`.
- AC6: List, `Session/{id}` and `SessionsOfTrack` report a race (`10`) as sprint (`100`) when, among the **finished**
  sessions of the same track and game version, (a) a sprint shootout (`14`–`18`) has a lower database id, or (b) a
  race 2 (`11`) has a higher database id with no other race (`10`) between them by database id. No other session type
  is relabelled; the decision uses the stored types only.
- AC7: `GET api/FastestLap/FastestLap/{trackId}` returns `diffReference` = lap time − reference time in ms, negative
  when the lap is faster.
- AC8: `FastestLapDataOfSession` returns `referenceDifferenceHumanLapTime` and `…Sector1Time`–`…Sector3Time` as human
  time − reference time: `+s.fff` / `-s.fff`, from one minute on `+m:ss.fff` / `-m:ss.fff`, `0.000` when equal.
- AC9: `CalculateTimes.matchTimeDiffOutput` formats a negative value as `-` followed by the format of its absolute
  value (`-1500` → `-01.500`, `-61500` → `-01:01.500`); positive and zero values are unchanged.
- AC10: `LoadSessionTimeTable` has no top-level `fastestSector1`–`3`, `fastestSector1Driver`–`3Driver`, `fastestLap`,
  `fastestLapDriver`; a `drivers` entry only `participantId`, `arrayIndex`, `driverName`, `carNumber`, `nationality`,
  `teamName`; `timeTable` is ordered by `finishPosition` ascending.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `SessionsControllerGetSessionsOfTrackReturnsGameVersionAndTrack` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC2 | `enables delete only for digits`, `sends the typed code as text` (code `9007199254740993`) | `F1ServerApp/src/app/sessions/deletesession.component.spec.ts` |
| AC3 | `shows the message and stays open when nothing was deleted`, `closes with true when deleted` | `F1ServerApp/src/app/sessions/deletesession.component.spec.ts` |
| AC4 | `SessionsControllerDeleteSessionInChampionshipEmptiesSlotAndDeletes` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC5 | `TransactionRunnerExecuteAsyncRunsOperationInsideExecutionStrategy` (strategy double records that the operation ran inside its `ExecuteAsync`), `TransactionRunnerExecuteAsyncReturnsOperationResult` (`true` and `false` pass through on InMemory), `RepositoryFactoryExecuteInTransactionAsyncRunsOperation`; plus check: the Reviewer reads that `DeleteSessionAsync` runs every step inside the operation (commit and rollback are not observable on InMemory) | `F1Server.Tests/Repositories/TransactionRunnerTests.cs`, `F1Server.Tests/Repositories/RepositoryFactoryTests.cs` |
| AC6 | `SprintRaceDetectorMarkSprintRacesMarksRaceAfterSprintShootout`, `…MarksRaceBeforeRace2`, `…KeepsRaceWithRaceBeforeRace2`, `…IgnoresOtherTrackAndGameVersion`, `…KeepsOtherSessionTypes`, `…DecidesOnStoredTypes` | `F1Server.Tests/Service/SprintRaceDetectorTests.cs` |
| AC6 | `SessionsControllerGetSessionReportsRaceBeforeSecondRaceAsSprint`, `SessionsControllerGetSessionKeepsRace2AfterSprintShootout`, `SessionsControllerGetSessionIgnoresUnfinishedSprintShootout`, `SessionsControllerGetSessionsOfTrackReportsRaceAfterSprintShootoutAsSprint` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC7 | `FastestLapControllerFastestLapFasterThanReferenceReturnsNegativeDifference` | `F1Server.Tests/WebApi/Controllers/FastestLapControllerTests.cs` |
| AC8 | `RaceTimeFormatterFormatSignedTimeDifferenceNegativeReturnsMinusSign`, `…AboveOneMinuteReturnsMinutes`, `…ZeroReturnsZero` | `F1Server.Tests/Service/RaceTimeFormatterTests.cs` |
| AC8 | `FastestLapPerSessionCacheHumanLapFasterThanReferenceReturnsNegativeDifferences` | `F1Server.Tests/Cache/FastestLapPerSessionCacheTests.cs` |
| AC9 | `formats a negative difference with a minus sign` | `F1ServerApp/src/app/utils/calculatetimes.spec.ts` |
| AC10 | `SessionsControllerLoadSessionTimeTableOrdersTimeTableByFinishPosition`, `SessionsControllerLoadSessionTimeTableSerializesOnlyFilledFields` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |

## Approach

- **Track sessions (AC1).** `GetSessionsOfTrackAsync` sets `GameVersionId` and `TrackId` like the other two loads.
- **Dialog (AC2, AC3).** Layout: the existing label line and form field; the input `type="text"` with
  `inputmode="numeric"`, hint unchanged (`Enter session code`, while deleting `Deleting session...`), the message of
  AC3 as `mat-error`-styled text below the field. The URL segment is the trimmed string (digits only, so no encoding
  needed). Showing the code is the follow-up issue below.
- **Delete (AC4, AC5).** `DeleteSessionAsync` keeps its signature. The lookup of the session stays outside; then
  `dbFactory.ExecuteInTransactionAsync(operation)` runs the steps: remove content as today, then through
  `ChampionshipTrackRepository.RefreshRangeAsync` set each of the four slot ids equal to the session's id to `null`,
  then the session row (`RemoveAsync` by id); the operation returns `false` at the first step that returns `false`.
  `TransactionRunner.ExecuteAsync` calls `dbContext.Database.CreateExecutionStrategy().ExecuteAsync(...)`; inside the
  delegate it first calls `ChangeTracker.Clear()` (retry-safe: tracked slot rows auto-include sessions, fact 7a), begins
  the transaction, awaits the operation and commits only on `true`; disposal rolls back otherwise. An exception the
  strategy does not retry (a failing read) propagates as today (`500`). `RepositoryFactory.BeginTransaction()` is
  deleted (unused, fact 7). Cache removal and `InvalidateSessionList` stay as today, after the operation.
- **Labelling (AC6).** New `SprintRaceDetector.MarkSprintRaces`: groups `finishedSessions` by (`TrackId`,
  `GameVersionId`) once, decides every race of `sessions` against its group before it changes any type, then sets
  `Sprint`. Callers: list → `(sessions, sessions)`; `Session/{id}` → a second query, with the same `SessionAttributes` inner join and `DbIsFinished == 1` filter as the list, of the sessions with the
  same track and game version, projected to `SessionDbId`, `SessionType`, `TrackId`, `GameVersionId` (only when the
  session is a race); `SessionsOfTrack` → the loaded rows with `DbIsFinished == 1` as context, no extra query. The
  four private labelling methods of `SessionService` are deleted. A shared private factory for the two non-projected
  `SessionViewData` builds is the Dev's choice.
- **Differences (AC7–AC9).** `DiffReference` becomes `long`, computed as `(long)lap − reference`. The four human
  differences use `RaceTimeFormatter.FormatSignedTimeDifference(lap − reference)` (ms, `long`). `matchTimeDiffOutput`
  takes the sign first, then formats `Math.abs`.
- **Time table (AC10).** The fields of AC10 are deleted; `TimeTable` sorted by `FinishPosition` after it is built.

Early draft PR: no

## Options considered

Session code (not published), championship delete, labelling and time table: the options of records 0011–0014, each with why it
lost. Differences: one option — a signed type and an explicit sign are the only correct fix; the direction lap −
reference follows the existing `diffReference` and the final classification's `+` differences.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Db` | `Entity/RepositoryFactory.cs`, new `Entity/TransactionRunner.cs` | transaction method added, `BeginTransaction` deleted |
| `F1Server.Data` | `ViewData/SessionViewData.cs`, `FastestLapOfTrackViewData.cs`, `SessionTimeTableViewData.cs`, `DriverViewData.cs` | fields set, type changed, fields deleted |
| `F1Server.Service` | `Sessions/SessionService.cs`, new `Sessions/SprintRaceDetector.cs`, `Core/RaceTimeFormatter.cs`, `Cache/FastestLapPerSessionCache.cs`, `FastestLaps/FastestLapService.cs` | as *Approach* |
| `F1ServerApp` | `sessions/deletesession.component.{ts,html,css}`, `utils/calculatetimes.ts`, demo data | as *Approach* |

## Signatures (for the Dev's skeleton)

- `public static class SprintRaceDetector` with `public static void MarkSprintRaces(IReadOnlyList<SessionViewData> sessions, IReadOnlyCollection<SessionViewData> finishedSessions)`
- `public static string FormatSignedTimeDifference(long differenceMilliseconds)` on `RaceTimeFormatter`
- `public long DiffReference { get; set; }` on `FastestLapOfTrackViewData` (was `uint`)

- `public static class TransactionRunner` (`F1Server.Db.Entity`) with `public static async Task<bool> ExecuteAsync(DbContext dbContext, Func<Task<bool>> operation)`
- `public Task<bool> ExecuteInTransactionAsync(Func<Task<bool>> operation)` on `RepositoryFactory` (`false` without a context)

Deleted: `RepositoryFactory.BeginTransaction()`. Deleted: `SessionTimeTableViewData.FastestSector1`, `FastestSector2`, `FastestSector3`, `FastestSector1Driver`,
`FastestSector2Driver`, `FastestSector3Driver`, `FastestLap`, `FastestLapDriver`; `DriverViewData.StartingGridPosition`,
`FinishPosition`, `FastestSector1`, `FastestSector2`, `FastestSector3`, `FastestLapTime`, `TotalRaceTime`; private
`SessionService.MarkSprintRacesBeforeSecondRaces`, `MarkSprintRacesWithSprintQualifying`, `AdjustSessionTypes`,
`AdjustSessionTypeAsync`.

Web app (no skeleton): on `DeleteSessionComponent` `sessionCode: string = ''`, `isNotDeleted: boolean = false`, `canDelete(): boolean`.

## Test files

`F1Server.Tests/Service/SprintRaceDetectorTests.cs` (new),
`F1Server.Tests/Service/RaceTimeFormatterTests.cs`, `F1Server.Tests/Cache/FastestLapPerSessionCacheTests.cs`,
`F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs`, `F1Server.Tests/WebApi/Controllers/FastestLapControllerTests.cs`,
`F1ServerApp/src/app/sessions/deletesession.component.spec.ts` (new), `F1ServerApp/src/app/utils/calculatetimes.spec.ts` (new),
`F1Server.Tests/Repositories/TransactionRunnerTests.cs` (new), `F1Server.Tests/Repositories/RepositoryFactoryTests.cs`
(new or existing). New test doubles, Tester: `RecordingExecutionStrategy` and `RecordingExecutionStrategyFactory` in
`F1Server.Tests/Repositories/`, one file each.

Existing call sites: `FastestLapControllerTests.cs:162` compares a `uint` difference with the now `long`
`DiffReference` — the Dev adapts it in step 4 if it stops compiling, else the Tester in step 5. The existing sprint
tests of `SessionsControllerTests` keep their inputs and expectations.

Files no unit test can cover: none.

## Areas

- `docs/areas/sessions.md (+240 words)`: `SessionsOfTrack` "with the fields of a list item"; the sprint rule of AC6 replacing the sprint sentence; *Deleting a session* with slots and
  all-or-nothing; the list re-read sentence without "failed halfway"; `diffReference` and the human differences
  signed; time table fields and order; related decisions 0011–0014.
- `docs/areas/web-api.md (+25 words)`: *No authentication* (`:59`) is wrong today, whatever this change does: the verb
  rule stops only changes through a cross-site `GET`; under any-origin CORS a preflighted `POST` or `DELETE` from
  another site passes (Security finding 1).
- `docs/areas/web-app.md (+50 words)`: the delete dialog (code typed as text, message of AC3; the app does not show
  the code); the Tracks difference sign.
- `docs/areas/championships-statistics.md (+25 words)`: a slot is emptied when its session is deleted.

## Documentation updates

Dev, after the code is green: the four area documents as *Areas*; demo data — `sessionsoftrack/11.json` gets
`gameVersionId` 1 and `trackId` 11,
`fastestlap/fastestlapdataofsession/1.json` the differences `+16.310`, `+3.965`, `+8.366`, `+3.978`, `fastestlap/fastestlap/11.json`
unchanged. Tester: `docs/UNIT_TESTS.md (Test doubles +30 words)`, one line for the two strategy doubles.
`docs/ARCHITECTURE.md`, `README.md`, `.squad/project.md`: no change (sweep: no enumeration of session fields,
sprint rules or delete steps). Release-notes label: the orchestrator; not `breaking-change` (removed fields were
always `0`, changed differences were wrong).

## Architecture check

Repository access stays in `SessionService` through `RepositoryFactory`; the transaction runs inside each provider's
execution strategy (`TransactionRunner`), no schema change. Guarantees of `.squad/project.md` unaffected.

## Security considerations

- [ ] Limits: the dialog accepts 1–20 digits before any request; the route still rejects a non-`ulong` with `400`.
- [ ] No endpoint, log or demo file of this change carries a stored session's code (record 0011).
- [ ] Exceptions reaching a user: none new; the dialog shows only the fixed texts of AC3.

## Decision records

- `docs/decisions/0011-the-session-code-stays-unpublished.md` (Proposed; rewritten in place, unreleased)
- `docs/decisions/0012-deleting-a-session-empties-its-championship-slots.md` (Proposed)
- `docs/decisions/0013-one-sprint-race-rule-for-every-session-endpoint.md` (Proposed)
- `docs/decisions/0014-time-table-drops-the-fields-it-never-filled.md` (Proposed)

## Out of scope / follow-ups

Proposed issues for the orchestrator:

- "Delete a session from the web app with a code the user can see" — split from #729 by the Product Manager (record
  0011). Until it is done, deleting from the app stays unusable in practice: the app shows no session code, so a user
  can delete only with a code obtained outside the app (for the running session: `sessionGameId`). A safe
  design first restricts who can call the API from where: cross-origin access limited to the configured web app
  origin (today `WebHosting.cs:302-305` allows every origin, so any web page a user on the network opens could read a
  published code and send the `DELETE`), and then, if the code is to protect anything, it is returned only where a
  caller is entitled to delete (an authenticated or same-origin request) — otherwise the code is only a confirmation
  and the record says so. Includes: return the code as a JSON string (a `ulong` loses precision as a JavaScript
  number; `JsonNumberHandling.AllowReadingFromString | WriteAsString`, so the HybridCache round-trip of the session
  list still reads it), show it in the dialog, demo data with a made-up code above 2^53.
- "Restrict cross-origin access to the configured web app origin" — `WebHosting.cs:302-305` allows every origin, so
  any web page a user on the network opens can call every changing endpoint (create championships, assign sessions);
  a prerequisite of the issue above.

- "Sprint shootout rule marks every later race at the track as sprint" — the rule of AC6 (a) has no time window, so a
  shootout of an earlier weekend at the same track and game version relabels later Grand Prix races (record 0013).
- "Championship assignment labels sprints by its own shootout-only rule" — `ChampionshipService.AdjustSessionTypeAsync`
  (`:624-643`) can disagree with the session list (fact 13).
- "Route `#/deletesession` opens the delete dialog as a page without dialog data" — `app.module.ts:13` lazily loads
  `DeleteSessionComponent`, which injects `MAT_DIALOG_DATA`.

## Challenge

- **DA major 1 (user transaction fails under the retrying strategy): accepted.** Fact 7 corrected; the delete runs as
  one unit through the new `RepositoryFactory.ExecuteInTransactionAsync` / `TransactionRunner.ExecuteAsync` inside
  `CreateExecutionStrategy().ExecuteAsync`, transaction begun and committed inside the delegate, `ChangeTracker.Clear()`
  first; `BeginTransaction()` deleted; `F1Server.Db` added to the affected projects; AC5 now has unit tests (strategy
  double, InMemory pass-through) besides the Reviewer's check.
- **DA minor 2 (same set for the `Session/{id}` context): accepted.** The context query uses the list's
  `SessionAttributes` inner join and `DbIsFinished == 1` filter (*Approach*, *Labelling*).

## Security review

- **Finding 1 (publishing the code changes a security control): accepted.** (a) Tier raised to `security`. (b) Fact 3
  corrected (only the running session's code was public), fact 3a added, record 0011 *Context* corrected. (c) Record
  0011 carries the required consequence verbatim. (d) Accepting the risk that any web page can delete every session is
  a product decision the issue's wording does not settle, so it goes to the Product Manager (this revision's `RESULT`);
  the CORS restriction is proposed as a follow-up either way. `docs/areas/web-api.md` is added under *Areas*.
  **Product Manager's answer: C.** Codes stay unpublished; AC1's `sessionCode` and AC2's display moved to a follow-up
  issue (*Out of scope*); record 0011 rewritten as the decision not to publish the code; fact 12 dropped; the dialog
  keeps the text input and the message of AC3, which publish nothing. The `web-api.md` correction stays (the sentence
  is wrong today). The tier stays `security` (never lowered), though no security control changes any more.
- **Finding 2 (transaction defect; fact 4 wrong): accepted.** As DA major 1; `ExecuteInTransactionAsync` and
  `TransactionRunner.ExecuteAsync` are under *Signatures*; `TransactionRunnerExecuteAsyncRunsOperationInsideExecutionStrategy`
  fails on the `BeginTransaction` approach (no strategy runs); fact 4 corrected (`RemoveRangeAsync` saves tracked
  deletions, no `ExecuteDelete`).
