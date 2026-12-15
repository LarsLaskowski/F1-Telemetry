# Plan: Store the learned track shape off the packet processing thread

Source: Issue #706
Tier: standard — the shape insert moves from the packet processing thread to the existing background database writer, a behavior and threading change that creates, changes or removes no security control.
Security areas touched: none

## Problem / root cause

`MotionProcessor.Process` (`F1Server.Service/Processors/MotionProcessor.cs:117-120`) calls `StoreTrackShape` as soon as
`recorder.IsReadyToStore`; `StoreTrackShape` (lines 69-84) opens a `RepositoryFactory` and calls
`TrackShapeStorage.StoreShape` (`F1Server.Service/Tracks/TrackShapeStorage.cs:35-67`), which builds the points, runs the
"shape exists" query and inserts one `TrackShapes` row with all its `TrackShapePoints` rows synchronously.
`Process` runs inside `PacketProcessor.ProcessPacket`'s `lock (_lockObj)` (`F1Server.Service/Runtime/PacketProcessor.cs:158`),
so every following packet waits for that query and insert. `DatabaseWriter`
(`F1Server.Service/Runtime/DatabaseWriter.cs`) already moves the telemetry inserts off this thread, but the shape does
not use it.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The shape is stored synchronously from `Process` on the packet thread under the processor lock | `MotionProcessor.cs:69-84,117-120`; `PacketProcessor.cs:158` | confirmed |
| 2 | `DatabaseWriter` runs jobs on one consumer task in FIFO order from an unbounded channel; an exception of a job is logged (`Error executing database writer job {JobType}!`) and the next job runs | `DatabaseWriter.cs:65-89,149-162` (`SingleReader = true`, one `ConsumeJobsAsync`) | confirmed |
| 3 | Jobs are not tied to a session entity: the existing job carries plain ids and entity rows (`LapDbId`, `ParticipantDbId`, `List<CarTelemetryEntity>`) and creates its own `RepositoryFactory`, so the writer is suitable (issue item 5 does not apply) | `InsertTelemetryBatchJob.cs:28-91` | confirmed |
| 4 | Pending jobs are written on shutdown | `TelemetryClient.cs:1296-1297` calls `DatabaseWriter.Shutdown()`, which completes the channel and waits for the consumer (`DatabaseWriter.cs:121-138`) | confirmed |
| 5 | `TrackShapeStorage.StoreShape(RepositoryFactory, TrackShapeRecorder, long)` has one production caller (`MotionProcessor`) and test callers in `TrackShapeStorageTests` (lines 43, 70, 93, 95, 113, 137), `TrackServiceTests` (136-138, 162-163), `TracksControllerTests` (175, 202), `PacketProcessorTrackShapeTests` (433) and `TrackShapeTestData` (155) | `grep -rn StoreShape` | confirmed |
| 6 | `TrackShapeBuilder.IsComplete` never turns false once true (a segment only ever gains its first position), so `Build()` never returns `null` for a recorder with `IsReadyToStore`, which requires `Builder.IsComplete` | `TrackShapeBuilder.cs:135-169`, `TrackShapeRecorder.cs:197-202` | confirmed |
| 7 | `IsReadyToStore` can be set by `AddLapData` as well; the store still happens only from `MotionProcessor` with the next Motion packet | `TrackShapeRecorder.cs:161-171,197-202`; `LapDataProcessor.cs:775` | confirmed |
| 8 | A unique index on `TrackId`/`GameVersionId` exists; a failing insert (also a unique violation) is caught by `RepositoryBase.Add`, logged (`AddEntityFailed`) and returns `false`, not thrown | `TrackShapeEntity.cs:12`; `RepositoryBase{TQueryable,TEntity}.cs:91-114` | confirmed |
| 9 | The EF Core in-memory provider of the tests does not enforce unique indexes, so the unique-index path of AC3 is not unit-testable; AC3's test covers the serialized "exists" check | to verify: not relied on by any test; the Tester confirms in step 5 that the AC3 test counts shapes after two jobs rather than relying on an index violation | unverified |
| 10 | The log methods `TrackShapeStored(trackId, sampleCount)` and `TrackShapeNotStored(trackId)` are source-generated `[LoggerMessage]` methods of the internal `MotionProcessorLog`; their event name is the method name, which `RecordingLogger.EventNames` records | `MotionProcessorLog.cs:18-27`; `F1Server.Tests/Data/RecordingLogger.cs` | confirmed |
| 11 | The issue names `TrackShapeRepositoryTests`; no such file exists. The repository-level shape tests are `F1Server.Tests/Service/TrackShapeStorageTests.cs` | `find F1Server.Tests -name '*TrackShape*'` | refuted |
| 12 | `MotionProcessorTests.MotionProcessorProcessThreeLapsStoresTrackShapeAsync` reads the stored shape right after `DriveLaps`; two negative tests (`…OneLapStoresNoTrackShape`, `…IncompleteLapKeepsRecording`) and `PacketProcessorTrackShapeTests.PacketProcessorReplayRecordedSessionStoresNoShapeAndBuildsOutlineAsync` assert that no shape exists — without a flush the negative ones would pass even if a job were pending | `MotionProcessorTests.cs:283-350`; `PacketProcessorTrackShapeTests.cs:377-414` | confirmed |
| 13 | The test assembly runs without parallelism, so the static `DatabaseWriter` is shared by one test at a time | `F1Server.Tests/TestInitializer.cs:7` (`[assembly: DoNotParallelize]`) | confirmed |
| 14 | Code on the packet thread still calls `DatabaseWriter.Flush()` (`ParticipantRuntimeData.RemoveLap`, `SessionProcessor.ClearPreviousSessionData`, `PacketProcessor.RemoveInvalidSessionFromDatabase`, `FinalClassificationProcessor`), so such a flush now also waits for a pending shape job | `ParticipantRuntimeData.cs:261`, `SessionProcessor.cs:485`, `PacketProcessor.cs:782`, `FinalClassificationProcessor.cs:90`; accepted in *Architecture check* | confirmed |
| 15 | `SessionProcessor.PrepareTrackShapeRecorder` still runs the "shape exists" query on the packet thread once per session start | `SessionProcessor.cs:536-541`; see *Out of scope* | confirmed |
| 16 | `docs/ARCHITECTURE.md` mentions the database writer nowhere; its *Learned track shapes* section says `TrackShapeRepository` stores the shape | `grep -in "writer" docs/ARCHITECTURE.md` (no hit); `ARCHITECTURE.md:117-126` | confirmed |

## Acceptance criteria

- AC1: When `MotionProcessor.Process` finds the recorder ready to store, it sets `recorder.IsFinished = true`, builds
  the shape in memory and enqueues it to `DatabaseWriter`; it performs no database call for the shape: while the
  writer's consumer is held, the shape does not exist after `Process` returned, the recorder is finished and takes no
  further positions, and once the writer has run, exactly that shape (one point every 5 m) is stored.
- AC2: `StoreTrackShapeJob.ExecuteAsync` stores the captured shape (track id, game version id, track length, point
  spacing, sample count, all points) when no shape exists for its track and game version and logs `TrackShapeStored`
  with the track id and sample count; when a shape exists, it stores nothing, leaves the existing shape unchanged and
  logs `TrackShapeNotStored` with the track id.
- AC3: Two jobs for the same track and game version run through `DatabaseWriter` store exactly one shape; the second
  logs `TrackShapeNotStored`, and no exception leaves the job (a failed insert, the unique index included, is logged
  through `RepositoryBase.Add` and reported as not stored).
- AC4: `TrackShapeStorage.CreateShape` builds the shape entity from a recorder without a database (all metadata and
  points) and returns `null` for a recorder whose builder is incomplete; `StoreShape` with an entity stores it unless a
  shape of its track and game version exists; the existing `StoreShape` with a recorder keeps its behavior and callers.
- AC5: `docs/ARCHITECTURE.md`, section *Learned track shapes*, says that the shape is stored through the background
  database writer.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `MotionProcessorProcessReadyShapeEnqueuesStoreWithoutDatabaseCallAsync` | `F1Server.Tests/Processors/MotionProcessorTests.cs` |
| AC2 | `StoreTrackShapeJobExecuteNewShapeStoresShapeAndLogsStoredAsync`, `StoreTrackShapeJobExecuteExistingShapeStoresNothingAndLogsNotStoredAsync` | `F1Server.Tests/Runtime/StoreTrackShapeJobTests.cs` |
| AC3 | `StoreTrackShapeJobExecuteTwoJobsSameTrackStoresOneShapeAsync` | `F1Server.Tests/Runtime/StoreTrackShapeJobTests.cs` |
| AC4 | `TrackShapeStorageCreateShapeCompleteRecorderReturnsShapeWithPoints`, `TrackShapeStorageCreateShapeIncompleteRecorderReturnsNull`, `TrackShapeStorageStoreShapeEntityExistingShapeReturnsFalse` | `F1Server.Tests/Service/TrackShapeStorageTests.cs` |
| AC5 | `check: the Reviewer reads the *Learned track shapes* section of docs/ARCHITECTURE.md in step 8` | — |

Test design the Tester follows:

- AC1: enqueue a `GatedJob` (new double, below) before driving three laps with `DriveLaps` (game version 2025, a
  track id not used by other tests); after `DriveLaps` assert `IsFinished`, `ExistsShape` false and that a further
  Motion/LapData frame adds no position; then `Release()` the gate, `await DatabaseWriter.FlushAsync()` and assert the
  stored shape has `TrackLength / 5` points. The gate is released in a `finally`, and the test carries a `[Timeout]`,
  so a failure cannot leave the shared writer blocked. The test drives Motion and LapData only, without participants,
  so no packet-thread code calls `DatabaseWriter.Flush()` while the gate holds the writer (fact 14).
- AC2/AC3: the jobs get a `RecordingLogger`; the shape comes from `TrackShapeStorage.CreateShape` over
  `TrackShapeTestData.CreateCompleteRecorder`; AC2 runs `ExecuteAsync` directly, AC3 enqueues both jobs and awaits
  `DatabaseWriter.FlushAsync()`, then counts the rows of the track and game version through `TrackShapeRepository` and
  the event names (`TrackShapeStored` once, `TrackShapeNotStored` once). Each test removes its shapes afterwards.

## Approach

1. `TrackShapeStorage` (`F1Server.Service/Tracks/TrackShapeStorage.cs`): split `StoreShape` into
   `CreateShape(recorder, gameVersionDbId)` — `recorder.Builder.Build()`, `null` when it returns `null`, otherwise the
   `TrackShapeEntity` with its points and `CreationTimestamp = DateTime.UtcNow`, exactly the mapping of today's lines
   44-64 — and `StoreShape(dbFactory, shape)`, which returns `false` when `ExistsShape(dbFactory, shape.TrackId,
   shape.GameVersionId)` and otherwise `TrackShapeRepository.Add(shape) == true`. The existing
   `StoreShape(dbFactory, recorder, gameVersionDbId)` becomes `CreateShape` followed by the entity overload, so its
   test callers stay unchanged. The two `StoreShape` overloads stand next to each other (S4136). The exists check and
   the insert exist once, used by the job and the tests.
2. New `F1Server.Service/Runtime/StoreTrackShapeJob.cs`, `internal class StoreTrackShapeJob : IDatabaseWriterJob`
   (suffix `Job` like `InsertTelemetryBatchJob`): the constructor stores the shape entity and the logger in readonly
   fields; `ExecuteAsync` opens `RepositoryFactory.CreateInstance()` in a `using` block, calls
   `TrackShapeStorage.StoreShape(dbFactory, _shape)` and logs `_logger?.TrackShapeStored(_shape.TrackId,
   _shape.SampleCount)` or `_logger?.TrackShapeNotStored(_shape.TrackId)` (`MotionProcessorLog`, unchanged), then
   returns `Task.CompletedTask`. No catch: an exception other than a failed insert (a lost connection during the
   exists query) is logged by `DatabaseWriter`'s consumer, as for every job.
3. `MotionProcessor.StoreTrackShape`: `recorder.IsFinished = true` first (unchanged), then
   `TrackShapeStorage.CreateShape(recorder, GameInfo.DbId)` on the packet thread; a non-null shape is enqueued with
   `DatabaseWriter.Enqueue(new StoreTrackShapeJob(shape, Logger))`, a `null` one logs `TrackShapeNotStored` at once
   (unreachable through `Process` by fact 6; the Dev reports that branch condition to the coverage gate if it is the
   only one uncovered). No `RepositoryFactory` remains in `MotionProcessor`; the XML summary of `StoreTrackShape`
   says the shape is handed to the database writer. The `using F1Server.Db.Entity;` is kept only if still needed.
4. The entity is created on the packet thread and handed over through the channel, which orders the writes before the
   consumer's reads; neither thread touches it afterwards, and the builder is never touched off the packet thread.

Exactly one shape per track and game version: the single consumer runs the jobs one after the other, so the second
job's exists check sees the first job's committed row; the unique index catches anything else (fact 8).

Early draft PR: no

## Options considered

1. **A `StoreTrackShapeJob` on the existing `DatabaseWriter`** (chosen): no new mechanism, FIFO order gives the
   one-shape-per-track guarantee without locking.
2. **Keep the synchronous insert** (issue item 5): only for an unsuitable writer; fact 3 shows it is suitable.
3. **A separate background task (`Task.Run`) per shape**: the issue forbids a second mechanism, and two such tasks
   could run their exists checks concurrently, leaving only the unique index.
4. **Capture the values in a new data type** (track id, game version, length, spacing, sample count, point list) and
   map it to the entity inside the job, as the issue's example suggests: duplicates every field of
   `TrackShapeEntity`; the untracked entity is a plain object, as the `CarTelemetryEntity` rows of
   `InsertTelemetryBatchJob` are.
5. **An async exists query and `AddAsync` in the job**: needs an async copy of `StoreShape` beside the synchronous one
   the tests use (duplicated logic); the consumer thread may block, so the synchronous helper is kept.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Tracks/TrackShapeStorage.cs` | `CreateShape`, `StoreShape(RepositoryFactory, TrackShapeEntity)`; recorder overload composes them |
| `F1Server.Service` | `Runtime/StoreTrackShapeJob.cs` | new job |
| `F1Server.Service` | `Processors/MotionProcessor.cs` | `StoreTrackShape` enqueues the job |
| `F1Server.Tests` | `Runtime/GatedJob.cs` | new test double |
| `F1Server.Tests` | `Runtime/StoreTrackShapeJobTests.cs`, `Processors/MotionProcessorTests.cs`, `Service/TrackShapeStorageTests.cs`, `Runtime/PacketProcessorTrackShapeTests.cs` | new and adapted tests |

## Signatures (for the Dev's skeleton)

In `F1Server.Service/Tracks/TrackShapeStorage.cs` (`internal static class TrackShapeStorage`):

- `public static TrackShapeEntity? CreateShape(TrackShapeRecorder recorder, long gameVersionDbId)`
- `public static bool StoreShape(RepositoryFactory dbFactory, TrackShapeEntity shape)`
- unchanged signature, new body: `public static bool StoreShape(RepositoryFactory dbFactory, TrackShapeRecorder recorder, long gameVersionDbId)`

In `F1Server.Service/Runtime/StoreTrackShapeJob.cs`:

- `internal class StoreTrackShapeJob : IDatabaseWriterJob`
- `public StoreTrackShapeJob(TrackShapeEntity shape, ILogger? logger)`
- `public Task ExecuteAsync()` (region `IDatabaseWriterJob`, `/// <inheritdoc/>`)

`MotionProcessor.StoreTrackShape` stays private with its signature. Names checked against *Writing code*: no nested
type, at most three parameters, no keyword parameter names. The skeleton keeps the recorder overload's current body
working only if the Dev chooses to; its tests run against the final code.

## Test files

- `F1Server.Tests/Runtime/StoreTrackShapeJobTests.cs` (new), `F1Server.Tests/Runtime/GatedJob.cs` (new double:
  an `IDatabaseWriterJob` whose `ExecuteAsync` returns a task completed by `Release()`),
  `F1Server.Tests/Processors/MotionProcessorTests.cs`, `F1Server.Tests/Service/TrackShapeStorageTests.cs`.

Existing test code: no signature changes, so no call site breaks. Adapted by the Tester in step 5, because a stored
shape now appears only after the writer ran: `await DatabaseWriter.FlushAsync()` before the read in
`MotionProcessorProcessThreeLapsStoresTrackShapeAsync`, `MotionProcessorProcessOneLapStoresNoTrackShape`,
`MotionProcessorProcessIncompleteLapKeepsRecording` (the synchronous ones call `DatabaseWriter.Flush()`) and
`PacketProcessorReplayRecordedSessionStoresNoShapeAndBuildsOutlineAsync`; no assertion changes. The other
`StoreShape` callers (fact 5) call the recorder overload directly and stay unchanged.

Files no unit test can cover: none.

## Areas

- `docs/areas/track-shapes.md` (+45 words): under *When a shape is stored*, one bullet: the shape is stored in the
  background after the crossing that completes it, so packet processing does not wait for the database and the shape
  becomes visible shortly afterwards; a shape still waiting when the service stops is stored before it ends.

## Documentation updates

- `docs/ARCHITECTURE.md` (Dev): *Learned track shapes* — `MotionProcessor` builds the outline on the packet processing
  thread and hands it to the background database writer (`F1Server.Service/Runtime/DatabaseWriter.cs`), whose job stores
  it through `TrackShapeRepository`, so the insert never holds up packet processing. *Packet ingestion* step 6 ("The
  processor persists the object through `RepositoryFactory`"): add that a lap's car telemetry and a learned track shape
  are queued to that writer instead — the only enumeration of persistence paths the sweep found.
- `docs/areas/track-shapes.md` (Dev): as *Areas*.
- `docs/UNIT_TESTS.md` (Tester, Test doubles +20 words): one line for `GatedJob` beside `ThrowingJob`.
- No README, configuration or `.squad/project.md` change; the PR template's checklist asks for nothing else (no
  migration, no contract).

## Architecture check

The packet pipeline (`docs/ARCHITECTURE.md`, packet ingestion) keeps its order: the shape is built from the same
packets on the same thread; only the insert moves. Multi-database support: no schema change, the insert goes through
`TrackShapeRepository` as before. Observability: `TrackShapeStored` / `TrackShapeNotStored` are written as before, now from the writer's thread; an exception from the exists query or the insert is no longer logged as `ErrorProcessingMotionPacket` and no longer fails the Motion packet, but is logged by the writer as `Error executing database writer job {JobType}!`.
Residual wait (fact 14): a packet-thread flush right after a shape became ready (a session reset, a final
classification) waits for the shape insert, as it already waits for telemetry batches — once per track and game
version, accepted. No guarantee of `.squad/project.md` is touched.

## Security considerations

- [x] No limits: no parsed input changes.
- [x] No exception reaches a user-visible message: job failures are logged by the writer.

## Decision records

- none: the issue prescribes the existing database writer and forbids another mechanism; the resulting behavior goes
  into the area document.

## Out of scope / follow-ups

- The "shape exists" query of `SessionProcessor.PrepareTrackShapeRecorder` (fact 15) stays on the packet thread, once
  per session start like the other session-start queries; not a store.
- A session that starts while the previous session's shape is still queued learns the shape again and its own job is
  refused by the exists check (logged `TrackShapeNotStored`); no shape is lost or duplicated.

## Challenge notes

I checked the plan against the code and it holds up. I raise no major objections and three minor ones.

**Claims I confirmed in the code:**
- **Root cause:** `MotionProcessor.cs:69-84` and `:117-120` store the shape synchronously, inside the processor lock (`PacketProcessor.cs:158`).
- **The writer is suitable:** `DatabaseWriter.cs` has one consumer reading jobs in order (`SingleReader = true`), and its catch logs a failed job and carries on. `InsertTelemetryBatchJob` creates its own `RepositoryFactory` and is not tied to a session, so issue item 5 (keep the synchronous insert) does not apply.
- **`IsComplete` cannot become false again:** `TrackShapeBuilder.AddSample` only re-evaluates `IsComplete` when a segment gets its first position, so the `null` branch in `MotionProcessor` is unreachable, as fact 6 says.
- **A finished recorder ignores LapData too:** `AddMotion` and `AddLapData` both return early when `IsFinished` is set (`TrackShapeRecorder.cs`), so AC1's "a further frame adds no position" holds.
- **The AC1 test reaches no flush while the writer is gated:** `MotionProcessorTests.CreateSessionRuntimeData` creates no participants, and `LapDataProcessor.cs:775` adds lap data before its `HasParticipants` check. `DriveLaps` therefore never reaches `DatabaseWriter.Flush`.
- **Test list is complete:** the tests that read a stored shape right after processing are exactly the four the plan lists (`MotionProcessorTests.cs:283/311/333`, `PacketProcessorTrackShapeTests.cs:377`). The test at :418 and `ProcessorErrorHandlingTests.cs:443` are not affected.

**Minor objections** (for the plan's *Challenge notes*):

1. **minor: a timed-out AC1 test can leave the shared writer blocked.** The `finally` only runs if the test method itself finishes. If the test hangs and MSTest's `[Timeout]` abandons it, the gate is never released, and every later test that flushes the shared static writer hangs too (`[assembly: DoNotParallelize]`, `TestInitializer.cs:7`).
   - Instruction to the Tester: also release any open `GatedJob` in a `[TestCleanup]` of the class. Alternatively, make `GatedJob.ExecuteAsync` finish on its own after a bounded wait.

2. **minor: the *Architecture check* claim "the same log events are written" is not quite right.** Today an exception from the "exists" query or the insert is caught in `MotionProcessor.Process` (`MotionProcessor.cs:123-130`). It is logged as `ErrorProcessingMotionPacket`, the Motion packet is reported as failed (`isProcessed = false`, `LastExceptionType`) and `RecordSlowProcessingActivity` records it as failed. After the change the same exception is logged only by the writer, as the generic `Error executing database writer job {JobType}!` (`DatabaseWriter.cs:149-162`).
   - Instruction to the Dev: correct that sentence in the plan.
   - The area document's "When storing a shape fails, the server logs it and does not retry" (`docs/areas/track-shapes.md:109`) still holds and needs no change.
   - No test may expect `ErrorProcessingMotionPacket` or a failed Motion packet when the store fails.

3. **minor: the area bullet can promise the store at shutdown, but not its log line.** `TelemetryClient.Dispose` disposes `_applicationData.LoggerFactory` (`TelemetryClient.cs:1273`) before it calls `DatabaseWriter.Shutdown()` (`:1297`). A shape job drained at shutdown is stored, but its `TrackShapeStored` line may be lost. The same is already true for the telemetry batches.
   - Instruction to the Dev: keep the new bullet in `docs/areas/track-shapes.md` to "stored before the service ends" and do not mention logging there. Do not change the dispose order in this change.

Relevant files:
- /home/user/F1-Telemetry/specs/issue-706/plan.md
- /home/user/F1-Telemetry/F1Server.Service/Processors/MotionProcessor.cs
- /home/user/F1-Telemetry/F1Server.Service/Runtime/DatabaseWriter.cs
- /home/user/F1-Telemetry/F1Server.Service/TelemetryClient.cs
- /home/user/F1-Telemetry/F1Server.Tests/Processors/MotionProcessorTests.cs
- /home/user/F1-Telemetry/docs/areas/track-shapes.md
