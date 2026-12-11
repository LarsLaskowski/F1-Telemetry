# Plan: Track shapes are stored on more evidence and can be relearned

Source: Issue #693 | [spec.md](spec.md)
Tier: security — the change adds a route reachable without login (`DELETE api/Tracks/Track/{trackId}/Shape/{gameVersionId}`), which is network exposure under *Tiers*.
Security areas touched: Anonymous Web API (`TracksController` DELETE; CORS unchanged)

## Problem / root cause

See [spec.md](spec.md), *Problem*.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The shape becomes ready at the first crossing once `Builder.IsComplete` | `TrackShapeRecorder.CheckStartLineCrossing` | confirmed |
| 2 | `IsOnRaceTrack` accepts `InLap` with pit status `None`; its only callers are `PairFrame` and the tests | `TrackShapeRecorder.IsOnRaceTrack`; grep `IsOnRaceTrack` (`TrackShapeRecorderTests`, `PacketProcessorTrackShapeTests.GetRecordedTrackPositions`) | confirmed |
| 3 | A full segment rejects new samples | `TrackShapeBuilder.AddSample` (`MaxSamplesPerSegment`) | confirmed |
| 4 | `StoreShape` returns early when a shape exists; `PrepareTrackShapeRecorder` creates no recorder then, and checks once per `SessionRuntimeData` | `TrackShapeStorage.StoreShape`, `SessionProcessor.PrepareTrackShapeRecorder` (`IsTrackShapeChecked`) | confirmed |
| 5 | A new session gets new runtime data, so after a delete its check finds no shape and creates a recorder | same method; `IsTrackShapeChecked` lives on `SessionRuntimeData` | confirmed |
| 6 | The points FK cascades on delete in all three providers and in the model | MsSql `Update19.cs`, MySql `Update24.cs`, PostgreSql `Update19.cs`: `onDelete: ReferentialAction.Cascade`; `F1ServerDbContext` `OnDelete(DeleteBehavior.Cascade)` | confirmed |
| 7 | `RemoveWhere` uses `ExecuteDelete` on relational providers and returns the removed count, -1 on failure; the in-memory branch loads and removes without dependents | `RepositoryBase{TQueryable,TEntity}.RemoveWhere` | confirmed |
| 8 | Track shape points are not auto-included | `F1ServerDbContext` auto-include list | confirmed |
| 9 | A 4xx/5xx without a body of its own gets a problem-details body | `docs/areas/web-api.md`, *Routes and formats* (documented project behavior) | confirmed |
| 10 | The six recordings contain no completed lap; 90 % fill is reached in all six | Devil's Advocate's simulation of the six recordings (spec *Challenge*, M1) | confirmed |
| 11 | With in-lap positions and standing positions excluded, each of the six replays still ends with `Builder.IsComplete` and passes the quality checks of the replay test | to verify: the Tester runs the adapted replay test in step 5 on the skeleton plus Dev's rules (step 6 at the latest); a recording that fails goes back to the Lead (mode `decide`) | unverified |
| 12 | Tests run serially and share the in-memory database `F1TelemetryTest` | `TestInitializer.cs` `[assembly: DoNotParallelize]`; `F1ServerDbContext` | confirmed |
| 13 | `TracksControllerLog` uses event ids 1–7 | `F1Server.WebApi/Controllers/TracksControllerLog.cs` | confirmed |
| 14 | A `SessionService` subclass with a `virtual` method is the precedent for a failing service double | `FailingSessionService`, `SessionService.GetSessionsAsync` | confirmed |

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `TrackShapeRecorderAddLapDataOneLapOfOneCarIsNotReadyToStore`, `TrackShapeRecorderAddLapDataTwoCompletedLapsIsReadyToStore`, `TrackShapeRecorderAddLapDataFilledRatioBelowMinimumIsNotReadyToStore`, `TrackShapeRecorderAddLapDataUncountedCrossingAfterTwoLapsIsReadyToStore` | `F1Server.Tests/Service/TrackShapeRecorderTests.cs` |
| AC1 | `TrackShapeBuilderFilledRatioReturnsShareOfFilledSegments` | `F1Server.Tests/Service/TrackShapeBuilderTests.cs` |
| AC2 | `TrackShapeRecorderAddLapDataFirstCrossingCountsNoLap`, `TrackShapeRecorderAddLapDataFlyingLapIntoInLapCountsLap`, `TrackShapeRecorderAddLapDataFlashbackAcrossStartLineCountsNoExtraLap`, `TrackShapeRecorderAddLapDataCarBackFromPitLaneCountsNoLap` | `F1Server.Tests/Service/TrackShapeRecorderTests.cs` |
| AC3 | `TrackShapeRecorderAddLapDataCarOnInLapAddsNoPosition` | `F1Server.Tests/Service/TrackShapeRecorderTests.cs` |
| AC4 | `TrackShapeRecorderAddLapDataStandingCarAddsOnePosition`, `TrackShapeRecorderAddLapDataRejectedPositionKeepsLastAcceptedPosition`, `TrackShapeRecorderAddLapDataTwoCarsAtSameSpotAddBothPositions` | `F1Server.Tests/Service/TrackShapeRecorderTests.cs` |
| AC5 | `TrackShapeBuilderAddSampleFullSegmentReplacesOldestPosition` (renamed from `TrackShapeBuilderAddSampleFullSegmentReturnsFalse`), `TrackShapeBuilderAddSampleFullSegmentKeepsSampleCount` | `F1Server.Tests/Service/TrackShapeBuilderTests.cs` |
| AC6 | `TracksControllerDeleteTrackShapeExistingShapeReturnsNoContent`, `TracksControllerDeleteTrackShapeMissingShapeReturnsNotFound`, `TracksControllerDeleteTrackShapeTwiceReturnsNotFound`, `TracksControllerDeleteTrackShapeFailingDeleteReturnsInternalServerError`, `TracksControllerDeleteTrackShapeLogsRequestAndResult` | `F1Server.Tests/WebApi/Controllers/TracksControllerTests.cs` |
| AC6 | `TrackServiceDeleteTrackShapeOtherGameVersionKeepsShapeAsync` | `F1Server.Tests/Repositories/TrackShapeRepositoryTests.cs` |
| AC6 | `RepositoryBaseRemoveWhereAsyncRemovesMatchingEntities` | `F1Server.Tests/Repositories/RepositoryBaseTests.cs` |
| AC6 | `F1ServerDbContextTrackShapePointForeignKeyCascadesOnDelete` | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC7 | `PacketProcessorReplayAfterShapeDeleteRecordsShapeAgainAsync` | `F1Server.Tests/Runtime/PacketProcessorTrackShapeTests.cs` |
| AC8 | `PacketProcessorReplayRecordedSessionStoresNoShapeAndBuildsOutlineAsync` (adapted from `PacketProcessorReplayRecordedSessionLearnsTrackShapeAndPublishesLivePositionsAsync`) | `F1Server.Tests/Runtime/PacketProcessorTrackShapeTests.cs` |
| AC8 | `MotionProcessorProcessThreeLapsStoresTrackShapeAsync` (adapted from `MotionProcessorProcessDrivenLapStoresTrackShapeAsync`), `MotionProcessorProcessOneLapStoresNoTrackShape` | `F1Server.Tests/Processors/MotionProcessorTests.cs` |

Cases the tests use:
- AC1: one car, 3 m per frame on a 5000 m track. One lap: the first crossing counts no lap, so the shape is not ready. Three laps: two counted crossings, so it is ready. The ratio test fills 85 % of segments with no gap over 50 m (every seventh segment empty), crosses the line three times, and expects not ready. The uncounted-crossing test has car 0 complete two laps, then car 1 crosses for its first time while a sample is still missing at car 0's last crossing (filled ratio just under 90 %). The 0.9 threshold is reached by car 1's samples, and its uncounted crossing triggers.
- AC2: the in-lap case gives car 0 `FlyingLap` up to the line and `InLap` at the frame after it. The flashback case is lap distance 10 m → 4990 m → 5 m: one counted lap, not two. The pit case is car on track → `PitStatus.Pitting` → on track, then crossing: no lap.
- AC4: 60 identical positions of car 0 add 1. Positions 0.3 m apart add every second one. A position the builder rejects (lap distance −1, finite position) does not move the last accepted position. Cars 0 and 1 at one spot add 2.
- AC6: the 500 path uses the test double `FailingTrackService` (`F1Server.Tests/WebApi/Controllers/`), a `TrackService` whose `DeleteTrackShapeAsync` returns −1. The log test uses `TypedRecordingLogger<TracksController>` and expects the two new event names. That exactly one of two concurrent deletes answers `204` rests on `ExecuteDelete`'s affected-row count, which the in-memory provider cannot show; the Reviewer checks that the controller decides from the count only.
- AC7: replay the Austria recording; store a shape from its recorder's builder with `TrackShapeStorage.StoreShape`; replay again and expect `Session.TrackShapeRecorder` to be null. `DeleteTrackShapeAsync` returns 1; replay a third time and expect a recorder. The test ends with no shape stored, so AC8's test on the same track is unaffected.
- AC8: after each replay, no shape is stored (`GetTrackShapeAsync` is null) and `IsFinished` is false. `Session.TrackShapeRecorder.Builder.Build()` is not null and passes the existing length, closing, 95th-percentile and live-position checks against it.

## Approach

Early draft PR: no

**Builder** (`TrackShapeBuilder`):
- Segments become `Queue<TrackShapeSample>[]`.
- A full segment dequeues its oldest sample before enqueuing the new one and returns `true`. `SampleCount` counts held samples, so it stays put on a replacement: it is the number the outline is built from (AC5).
- New `FilledRatio`.
- XML docs of `AddSample`, `MaxSamplesPerSegment` and `SampleCount` follow the new behavior.

**Recorder** (`TrackShapeRecorder`):
- Three constants, `CompletedLaps`, and per-car state keyed by car index:
  - `_lastLapDistances` (exists);
  - `HashSet<int> _carsWithCrossing`: the car's previous crossing was seen;
  - `Dictionary<int, TrackShapeSample> _lastAcceptedSamples`.
- `PairFrame`:
  - A car failing `IsOnRaceTrack` (unchanged) loses its lap distance and its crossing flag.
  - A car on `InLap` skips sampling but still runs the crossing check (m3).
  - Every other car goes through a new private `TryAddSample(int carIndex, TrackShapeSample sample)`. It ignores the sample when the car's last accepted sample is less than `MinSampleDistance` away (3-D Euclidean distance of X, Y, Z). Otherwise it calls `Builder.AddSample` and stores the sample as the car's last accepted one only when that returns `true` (m1).
- `CheckStartLineCrossing`, a drop of more than half the track length:
  - `CompletedLaps++` if the car is in `_carsWithCrossing`;
  - adds the car to `_carsWithCrossing`;
  - then sets `IsReadyToStore` when `Builder.IsComplete && Builder.FilledRatio >= MinFilledRatio && CompletedLaps >= MinCompletedLaps`. Any crossing can trigger this (m2).
- An increase of more than half the track length (flashback backwards over the line) removes the car from `_carsWithCrossing` (E2).
- `PairFrame` stays within its current size by moving the per-car body into a private `AddCar(int carIndex, ILapDataBase lapData, ICarMotionDataBase motionData)`, which returns whether a sample was taken.
- The class summary and the `IsReadyToStore` docs follow the new rule.

**Delete**:
- `RepositoryBase` gets `RemoveWhereAsync`, the async twin of `RemoveWhere` (`ExecuteDeleteAsync` on relational providers, `ToListAsync` plus `SaveChangesAsync` otherwise; −1 and `LastError` on an exception). The `IgnoreAutoIncludes().Where(expression)` query both build moves into one private helper `GetRemoveQuery`, so the two share it.
- `TrackService.DeleteTrackShapeAsync` creates a `RepositoryFactory` with `using` and calls `RemoveWhereAsync(s => s.TrackId == trackId && s.GameVersionId == gameVersionId)` on `TrackShapeRepository`. It returns the count; the database cascade removes the points in the same statement, so no transaction is needed.
- `TracksController.DeleteTrackShape`:
  - starts the activity, logs `DeletingTrackShape`;
  - maps the count: > 0 → `NoContent()`, 0 → `NotFound()`, < 0 → `StatusCode(StatusCodes.Status500InternalServerError)`;
  - sets the activity status `Ok`, or `Error` on < 0, and logs `TrackShapeDeleted(count)`.
- No new user-visible text: the status codes are the output.

## Options considered

Options 1 and 2 were settled by the Product Manager on spec challenge M1 (spec *Challenge*).

1. **Two completed laps plus 90 % fill (chosen)** against a fill ratio alone, which stores after one lap of one car and breaks the issue's first criterion.
2. **Restate the replay tests (chosen, M1 option c)** against new longer recordings (option a).
3. **Flashback by backward lap-distance jump (chosen)** against the lap number. The test packets carry no lap number, and the jump uses data the recorder already follows.
4. **Standing rule in the recorder (chosen)** against the builder. Builder samples carry no car index, and the issue places the per-car state in the recorder.
5. **Points removed by the database cascade in one statement (chosen)** against an explicit points delete plus a transaction. The latter needs a new repository and queryable for the points, and the cascade exists in all three providers (fact 6).
6. **Count of removed rows decides 204/404 (chosen)** against an existence check before the delete (spec m4: concurrent deletes).
7. **500 without a body of its own (chosen)** against an empty body. An empty 500 would break the problem-details rule of *Web API* (fact 9).

Records: [0021](../../docs/decisions/0021-track-shapes-are-stored-on-two-completed-laps.md), [0022](../../docs/decisions/0022-a-learned-track-shape-can-be-deleted.md).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.Service | `Tracks/TrackShapeBuilder.cs` | ring buffer, `FilledRatio`, docs |
| F1Server.Service | `Tracks/TrackShapeRecorder.cs` | thresholds, completed laps, in-lap and standing rules, flashback |
| F1Server.Service | `Tracks/TrackService.cs` | `DeleteTrackShapeAsync` |
| F1Server.Db | `Entity/Repositories/Base/RepositoryBase{TQueryable,TEntity}.cs` | `RemoveWhereAsync`, shared `GetRemoveQuery` |
| F1Server.WebApi | `Controllers/TracksController.cs`, `Controllers/TracksControllerLog.cs` | delete action, two log messages |

## Signatures (for the Dev's skeleton)

- `TrackShapeBuilder`: `public float FilledRatio => FilledSegments / (float)SegmentCount;`
- `TrackShapeRecorder`: `public const float MinFilledRatio = 0.9f;`, `public const int MinCompletedLaps = 2;`, `public const float MinSampleDistance = 0.5f;`, `public int CompletedLaps { get; private set; }`
- `RepositoryBase<TQueryable, TEntity>`: `public async Task<int> RemoveWhereAsync(Expression<Func<TEntity, bool>> expression)`
- `TrackService`: `public virtual async Task<int> DeleteTrackShapeAsync(long trackId, long gameVersionId)` — removed shapes, 0 when none, −1 on failure
- `TracksController`: `[Route("Track/{trackId}/Shape/{gameVersionId}")] [HttpDelete] public async Task<IActionResult> DeleteTrackShape(long trackId, long gameVersionId)`
- `TracksControllerLog`: `[LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Track shape deleting ({TrackId}, game version {GameVersionId})...")] public static partial void DeletingTrackShape(this ILogger logger, long trackId, long gameVersionId);` and `[LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Track shape deleted ({DeletedShapes}).")] public static partial void TrackShapeDeleted(this ILogger logger, int deletedShapes);`

The skeleton holds the route and verb for real; the private recorder members are described in *Approach*. All names were checked against *Writing code*: no nested type, at most three parameters, and no member named after a keyword.

## Test files

The files of *Tests per criterion*, plus the test double `F1Server.Tests/WebApi/Controllers/FailingTrackService.cs` (Tester).

Existing tests a new criterion handles differently, adapted by the Tester:
- `PacketProcessorReplayRecordedSessionLearnsTrackShapeAndPublishesLivePositionsAsync` (AC8);
- `MotionProcessorProcessDrivenLapStoresTrackShapeAsync` with its helper `DriveLap`, which gains a lap count (AC8);
- `TrackShapeBuilderAddSampleFullSegmentReturnsFalse` (AC5).

`TrackShapeRecorderIsOnRaceTrackReturnsExpectedResult` stays unchanged: `InLap` remains on the race track (m3). The builder-only setups in `TracksControllerTests` and `TrackShapeRepositoryTests` add samples directly to the builder and are unaffected.

Files no unit test can cover: none.

## Areas

- `docs/areas/track-shapes.md` (about +260 words):
  - *Learning a shape*: no in-lap positions; the 0.5 m rule.
  - *Building the outline*: the oldest position is replaced instead of ignored.
  - *When a shape is stored*: the three conditions, a completed lap, the flashback, any crossing triggers.
  - *Storage per track and game version*: the "never … deleted" sentence becomes "deleted only through the delete endpoint, then learned again in the next recorded session"; the stored position count is the held count.
  - *Endpoints*: the `DELETE` line.
  - *Limits and errors*: 204/404/500.
  - *Related decisions*: 0021, 0022.
- `docs/areas/web-api.md` (+3 words): *No authentication* lists "delete track shapes" among the changing endpoints.

## Documentation updates

Written by the Dev against the built code, except where noted:
- `docs/areas/track-shapes.md`, `docs/areas/web-api.md`: as *Areas*.
- `docs/ARCHITECTURE.md`, *Learned track shapes*:
  - The flow sentence adds that `TrackService` deletes a shape on request.
  - A new bullet, "Why two completed laps", links 0021 and 0022.
  - No other enumeration there lists endpoints.
- `.squad/project.md (+3 words)`: on the *Anonymous Web API* line, the list of mutating actions becomes "`ChampionshipController` POST, `SessionsController` DELETE, `TracksController` DELETE". A product PR may edit `.squad/project.md` (`AGENTS.md`, *Related skills*). The Dev reports the exact text, and the orchestrator writes it in (`.squad/team.md`, *Files*).
- `docs/UNIT_TESTS.md (Test doubles +25 words)`, by the Tester: a line for `FailingTrackService`, in the form of the `FailingSessionService` line.
- No changelog exists. The checklist's migration item does not apply: no schema change.

Sweep: `docs/areas/sessions.md` ("Learned track shapes are not deleted" by a session delete) stays true. `docs/areas/live-session.md` (a 404 counts as not learned) stays true. README lists no track endpoints.

## Architecture check

No guarantee of `.squad/project.md` is weakened. Mutating actions keep their HTTP verb (DELETE). Database access stays in repositories created through `RepositoryFactory`. Multi-database support holds: one `ExecuteDelete` plus the FK cascade present in all three providers, and no migration. The observability hooks of the controller (activity, log messages) follow the other actions. The packet pipeline is unchanged except for the recorder's filtering.

## Security considerations

- [x] No limits: the route takes two `long` values bound by ASP.NET Core; a value that does not bind answers `400` with problem details ([Web API](../../docs/areas/web-api.md)).
- [x] Exceptions: a database exception in `RemoveWhereAsync` is caught, logged and counted. The user sees `500` with the framework's problem-details body and no exception text.
- Anonymous delete: anyone who reaches the service, including a preflighted cross-site `DELETE` under the any-origin CORS policy, can delete a shape, as with the session delete. The damage is bounded: the shape is relearned in the next recorded session ([0022](../../docs/decisions/0022-a-learned-track-shape-can-be-deleted.md)).

## Decision records

- `docs/decisions/0021-track-shapes-are-stored-on-two-completed-laps.md` (Proposed)
- `docs/decisions/0022-a-learned-track-shape-can-be-deleted.md` (Proposed)

## Out of scope / follow-ups

See spec *Out of scope*: no UI, no automatic relearning, no rule for a race car entering the pit entry while on track, no speed data.
