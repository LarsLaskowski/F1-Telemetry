# Plan: Session endpoints return inconsistent data and deletion is unusable

Source: Issue #729
Tier: standard — five behavior fixes in the session endpoints, the delete flow and the web app; the id and code match
of a delete stays as it is and is no access control (the code is already public through `sessionGameId`), so no
security control is created, changed or removed.
Security areas touched: Anonymous Web API and `/live` hub — `SessionsController` DELETE changes what it deletes
(championship slots) and the session code it checks becomes readable from the session endpoints

## Problem / root cause

1. **Delete in the app.** `deletesession.component.html:9` is `<input type="number">`, `deletesession.component.ts:69`
   types the code as `number` and `:85` concatenates that number into the URL: codes above 2^53 change. No endpoint
   returns the code (`SessionViewData` has no such field). On `false`, `next` (`:87-93`) only resets `isDeleting`;
   `complete` closes only when deleted, so the dialog stays open silently.
2. **Partial delete.** `SessionService.DeleteSessionAsync` (`SessionService.cs:401-439`) removes telemetry, laps and
   participants, each `RemoveRangeAsync` committing on its own (`ExecuteDelete`), then the session row, which a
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
| 3 | The code is already public | `LiveSessionDataController.cs:88` `SessionGameId`; `docs/areas/live-session.md:49` | confirmed |
| 4 | A championship slot blocks the session row's delete on a relational provider | `NoAction` FKs in `F1ServerDbContextModelSnapshot.cs:6685-6703` (MSSQL); each step commits alone (`RepositoryBase{TQueryable,TEntity}.cs` `RemoveRangeAsync` → `ExecuteDelete`); read from the schema, not run | confirmed |
| 5 | Championship results are derived at read time, no points per session | `ChampionshipService.cs:440-500`; `ChampionshipPointsEntity` has no session key | confirmed |
| 6 | No endpoint unassigns a session or deletes a championship | `ChampionshipController.cs` actions: GET, `CreateChampionship`, `IsActiveChampionship`, `IsSessionInChampionshipActive`, `AddToChampionship` | confirmed |
| 7 | `RepositoryFactory.BeginTransaction()` exists; the tests' InMemory provider ignores transactions | `RepositoryFactory.cs:207`; `F1ServerDbContext.cs:500` ignores `TransactionIgnoredWarning` | confirmed |
| 8 | Final classification and session attributes go with participant and session by DB cascade | snapshot `:6726-6729`, `:6791-6794` | confirmed |
| 9 | `SessionsOfTrack` returns `gameVersionId`/`trackId` `0` in real output | `F1ServerApp/src/demo-data/api/sessions/sessionsoftrack/11.json` | confirmed |
| 10 | The human reference differences wrap in real output | demo `fastestlapdataofsession/1.json`: lap 116641, reference 100331 → `"30.986"` = (2^32 − 16310) mod 60000 ms | confirmed |
| 11 | `LoadSessionTimeTable` and `DriverViewData` are used by no app code and no other server code | `grep` over `F1ServerApp/src` and `*.cs` | confirmed |
| 12 | `System.Text.Json` writes a `ulong` as a number; `JsonNumberHandling.WriteAsString` alone cannot read it back | to verify: the Tester's AC1 round-trip test in step 5 (flags `AllowReadingFromString = 1`, `WriteAsString = 2`; HybridCache serializes `SessionViewData`, record 0004) | unverified |
| 13 | Championship assignment has its own shootout-only copy of the rule | `ChampionshipService.cs:624-643`; related defect, follow-up | confirmed |

## Acceptance criteria

- AC1: `GET api/Sessions` items, `Session/{id}` and `SessionsOfTrack/{trackId}` items carry `sessionCode`, the
  stored session code as a JSON string of its decimal digits (exact above 2^53); `SessionsOfTrack` also fills
  `gameVersionId` and `trackId`. `SessionViewData` reads `sessionCode` back from that string.
- AC2: The delete dialog shows `Session code: <sessionCode>` (`Session code: unknown` without one) and a text input;
  *Delete* is enabled only while the trimmed input is 1–20 digits and no delete runs; the request is
  `api/sessions/deletesession/<sessionId>/<trimmed input>` with the input as typed, never converted to a number.
- AC3: On `false` the dialog stays open and shows `The session was not deleted. Check the session code and try again.`
  until the next attempt; on `true` it closes with `true`; an HTTP error keeps today's `Failed to delete session.`
- AC4: Deleting a session that a championship slot holds returns `true`, removes the session and its data and leaves
  every slot that held it empty; other slots keep their sessions.
- AC5: Every step of a delete (telemetry, laps, participants, slots, session) runs in one transaction that is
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
| AC1 | `SessionViewDataSerializeWritesSessionCodeAsString` (code 9007199254740993), `SessionViewDataDeserializeReadsSessionCodeFromString` | `F1Server.Tests/Data/SessionViewDataTests.cs` |
| AC1 | `SessionsControllerGetSessionsReturnsSessionCode`, `SessionsControllerGetSessionReturnsSessionCode`, `SessionsControllerGetSessionsOfTrackReturnsSessionCodeGameVersionAndTrack` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC2 | `shows the session code`, `enables delete only for digits`, `sends the typed code as text` | `F1ServerApp/src/app/sessions/deletesession.component.spec.ts` |
| AC3 | `shows the message and stays open when nothing was deleted`, `closes with true when deleted` | `F1ServerApp/src/app/sessions/deletesession.component.spec.ts` |
| AC4 | `SessionsControllerDeleteSessionInChampionshipEmptiesSlotAndDeletes` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC5 | check: the Reviewer reads `DeleteSessionAsync` in step 8 (InMemory ignores transactions, fact 7) | — |
| AC6 | `SprintRaceDetectorMarkSprintRacesMarksRaceAfterSprintShootout`, `…MarksRaceBeforeRace2`, `…KeepsRaceWithRaceBeforeRace2`, `…IgnoresOtherTrackAndGameVersion`, `…KeepsOtherSessionTypes`, `…DecidesOnStoredTypes` | `F1Server.Tests/Service/SprintRaceDetectorTests.cs` |
| AC6 | `SessionsControllerGetSessionReportsRaceBeforeSecondRaceAsSprint`, `SessionsControllerGetSessionKeepsRace2AfterSprintShootout`, `SessionsControllerGetSessionIgnoresUnfinishedSprintShootout`, `SessionsControllerGetSessionsOfTrackReportsRaceAfterSprintShootoutAsSprint` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |
| AC7 | `FastestLapControllerFastestLapFasterThanReferenceReturnsNegativeDifference` | `F1Server.Tests/WebApi/Controllers/FastestLapControllerTests.cs` |
| AC8 | `RaceTimeFormatterFormatSignedTimeDifferenceNegativeReturnsMinusSign`, `…AboveOneMinuteReturnsMinutes`, `…ZeroReturnsZero` | `F1Server.Tests/Service/RaceTimeFormatterTests.cs` |
| AC8 | `FastestLapPerSessionCacheHumanLapFasterThanReferenceReturnsNegativeDifferences` | `F1Server.Tests/Cache/FastestLapPerSessionCacheTests.cs` |
| AC9 | `formats a negative difference with a minus sign` | `F1ServerApp/src/app/utils/calculatetimes.spec.ts` |
| AC10 | `SessionsControllerLoadSessionTimeTableOrdersTimeTableByFinishPosition`, `SessionsControllerLoadSessionTimeTableSerializesOnlyFilledFields` | `F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs` |

## Approach

- **Session code (AC1).** `SessionViewData.SessionCode` (`ulong`, attribute below) set from `SessionEntity.SessionId`
  in all three loads (the list's EF projection included). Web app: `sessionCode: string` on `SessionViewApiData` and
  `SessionViewData` (`setSessionApiData` copies it).
- **Dialog (AC2, AC3).** Layout: the existing label line, then a paragraph `Session code: <code>` above the form field
  (selectable text), the input `type="text"` with `inputmode="numeric"`, hint `Enter the session code shown above`
  (while deleting: `Deleting session...`), the message of AC3 as `mat-error`-styled text below the field. The URL
  segment is the trimmed string (digits only, so no encoding needed).
- **Delete (AC4, AC5).** `DeleteSessionAsync` keeps its signature: after the session is found, `using` a
  `dbFactory.BeginTransaction()`; remove content as today, then through `ChampionshipTrackRepository.RefreshRangeAsync`
  set each of the four slot ids that equals the session's id to `null`, then the session row; stop at the first step
  that returns `false`; `Commit` only when all succeeded (disposal rolls back). Cache removal and
  `InvalidateSessionList` stay as today.
- **Labelling (AC6).** New `SprintRaceDetector.MarkSprintRaces`: groups `finishedSessions` by (`TrackId`,
  `GameVersionId`) once, decides every race of `sessions` against its group before it changes any type, then sets
  `Sprint`. Callers: list → `(sessions, sessions)`; `Session/{id}` → a second query of the finished sessions with the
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

Session code, championship delete, labelling and time table: the options of records 0011–0014, each with why it
lost. Differences: one option — a signed type and an explicit sign are the only correct fix; the direction lap −
reference follows the existing `diffReference` and the final classification's `+` differences.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Data` | `ViewData/SessionViewData.cs`, `FastestLapOfTrackViewData.cs`, `SessionTimeTableViewData.cs`, `DriverViewData.cs` | field added, type changed, fields deleted |
| `F1Server.Service` | `Sessions/SessionService.cs`, new `Sessions/SprintRaceDetector.cs`, `Core/RaceTimeFormatter.cs`, `Cache/FastestLapPerSessionCache.cs`, `FastestLaps/FastestLapService.cs` | as *Approach* |
| `F1ServerApp` | `data/sessiondata_api.ts`, `data/sessionviewdata.ts`, `sessions/deletesession.component.{ts,html,css}`, `utils/calculatetimes.ts`, demo data | as *Approach* |

## Signatures (for the Dev's skeleton)

- `[JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] public ulong SessionCode { get; set; }` on `SessionViewData`
- `public static class SprintRaceDetector` with `public static void MarkSprintRaces(IReadOnlyList<SessionViewData> sessions, IReadOnlyCollection<SessionViewData> finishedSessions)`
- `public static string FormatSignedTimeDifference(long differenceMilliseconds)` on `RaceTimeFormatter`
- `public long DiffReference { get; set; }` on `FastestLapOfTrackViewData` (was `uint`)

Deleted: `SessionTimeTableViewData.FastestSector1`, `FastestSector2`, `FastestSector3`, `FastestSector1Driver`,
`FastestSector2Driver`, `FastestSector3Driver`, `FastestLap`, `FastestLapDriver`; `DriverViewData.StartingGridPosition`,
`FinishPosition`, `FastestSector1`, `FastestSector2`, `FastestSector3`, `FastestLapTime`, `TotalRaceTime`; private
`SessionService.MarkSprintRacesBeforeSecondRaces`, `MarkSprintRacesWithSprintQualifying`, `AdjustSessionTypes`,
`AdjustSessionTypeAsync`.

Web app (no skeleton): `sessionCode: string` on `SessionViewApiData` and `SessionViewData`; on
`DeleteSessionComponent` `sessionCode: string = ''`, `isNotDeleted: boolean = false`, `canDelete(): boolean`.

## Test files

`F1Server.Tests/Data/SessionViewDataTests.cs` (new), `F1Server.Tests/Service/SprintRaceDetectorTests.cs` (new),
`F1Server.Tests/Service/RaceTimeFormatterTests.cs`, `F1Server.Tests/Cache/FastestLapPerSessionCacheTests.cs`,
`F1Server.Tests/WebApi/Controllers/SessionsControllerTests.cs`, `F1Server.Tests/WebApi/Controllers/FastestLapControllerTests.cs`,
`F1ServerApp/src/app/sessions/deletesession.component.spec.ts` (new), `F1ServerApp/src/app/utils/calculatetimes.spec.ts` (new).

Existing call sites: `FastestLapControllerTests.cs:162` compares a `uint` difference with the now `long`
`DiffReference` — the Dev adapts it in step 4 if it stops compiling, else the Tester in step 5. The existing sprint
tests of `SessionsControllerTests` keep their inputs and expectations.

Files no unit test can cover: none.

## Areas

- `docs/areas/sessions.md (+260 words)`: `sessionCode` in the list item; `Session/{id}` and `SessionsOfTrack` "with the
  fields of a list item"; the sprint rule of AC6 replacing the sprint sentence; *Deleting a session* with slots and
  all-or-nothing; the list re-read sentence without "failed halfway"; `diffReference` and the human differences
  signed; time table fields and order; related decisions 0011–0014.
- `docs/areas/web-app.md (+70 words)`: the delete dialog (code shown, typed, message); the Tracks difference sign.
- `docs/areas/championships-statistics.md (+25 words)`: a slot is emptied when its session is deleted.

## Documentation updates

Dev, after the code is green: the three area documents as *Areas*; demo data — `sessions.json`, `session/1.json`
and `sessionsoftrack/11.json` get `"sessionCode": "9007199254740993"` (11.json also `gameVersionId` 1, `trackId` 11),
`fastestlap/fastestlapdataofsession/1.json` the differences `+16.310`, `+3.965`, `+8.366`, `+3.978`, `fastestlap/fastestlap/11.json`
unchanged. `docs/ARCHITECTURE.md`, `README.md`, `.squad/project.md`: no change (sweep: no enumeration of session fields,
sprint rules or delete steps). Release-notes label: the orchestrator; not `breaking-change` (removed fields were
always `0`, changed differences were wrong).

## Architecture check

Repository access stays in `SessionService` through `RepositoryFactory`; the transaction uses the factory's own
`BeginTransaction` on all three providers, no schema change. Guarantees of `.squad/project.md` unaffected.

## Security considerations

- [ ] Limits: the dialog accepts 1–20 digits before any request; the route still rejects a non-`ulong` with `400`.
- [ ] Exceptions reaching a user: none new; the dialog shows only the fixed texts of AC3.

## Decision records

- `docs/decisions/0011-session-code-is-returned-as-text-and-shown-for-deleting.md` (Proposed)
- `docs/decisions/0012-deleting-a-session-empties-its-championship-slots.md` (Proposed)
- `docs/decisions/0013-one-sprint-race-rule-for-every-session-endpoint.md` (Proposed)
- `docs/decisions/0014-time-table-drops-the-fields-it-never-filled.md` (Proposed)

## Out of scope / follow-ups

Proposed issues for the orchestrator:

- "Sprint shootout rule marks every later race at the track as sprint" — the rule of AC6 (a) has no time window, so a
  shootout of an earlier weekend at the same track and game version relabels later Grand Prix races (record 0013).
- "Championship assignment labels sprints by its own shootout-only rule" — `ChampionshipService.AdjustSessionTypeAsync`
  (`:624-643`) can disagree with the session list (fact 13).
- "Route `#/deletesession` opens the delete dialog as a page without dialog data" — `app.module.ts:13` lazily loads
  `DeleteSessionComponent`, which injects `MAT_DIALOG_DATA`.
