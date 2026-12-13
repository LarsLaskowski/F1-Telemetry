# Plan: Align the track shape and live position tests with docs/UNIT_TESTS.md

Source: Issue #703
Tier: tests — the diff changes only files under `F1Server.Tests/`; no production code, no `docs/UNIT_TESTS.md` edit.
Security areas touched: none
Plan size: nine test files and three new test groups; the verified facts and the per-file edits cannot be shorter.

## Problem / root cause

Tests added in #659, #660, #664, #667 and #688 break rules of `docs/UNIT_TESTS.md` (*Testing against the database*,
*Avoid logic in tests*, *Avoid multiple acts*, specific asserts, one class per type), and three behaviors lack a test.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `PacketProcessorTrackShapeTests` builds `new F1ServerDbContext()` only to read the design-time model's seed data | `Runtime/PacketProcessorTrackShapeTests.cs:67-70`; other `new F1ServerDbContext(options)` uses (`TransactionRunnerTests`, `AutoIncludeTests`, `F1ServerDbContextTests`) test the context itself, outside the issue's file list | confirmed |
| 2 | A repository can reach its context: `RepositoryBase<,>.GetDbContext()` is protected, `DriverRepository` is unsealed with a public `(F1ServerDbContext)` constructor, which `RepositoryFactory`'s activator requires; the pooled context uses the same `ConfigureOptions` as the parameterless one (no compiled model) | `RepositoryBase{TQueryable,TEntity}.cs:739`, `DriverRepository.cs:18`, `RepositoryFactory.cs`, `F1ServerDbContext.cs:139,661` | confirmed |
| 3 | `Console.WriteLine` at lines 323 (static `VerifyLivePositions`) and 386 (test body); loop in a test body at 363-366; `Assert.IsTrue(...All(...))` at 314-315 | the file | confirmed |
| 4 | Recording rates: 2021/2022 3 Hz, 2023/2024 6.7 Hz, 2025 10 Hz, 2026 20 Hz (comment says "2 - 3 Hz") | median motion-packet interval of each `SampleData/TrackShape/*.packets.gz`, scratch script | confirmed |
| 5 | The class adds tracks (issue) — `TestInitializer` adds tracks 0-42, the class uses 0, 2, 7, 13, 17, 29, so `GetOrAddTrack` never adds | `TestInitializer.SeedTracks` | refuted |
| 5a | It adds seed drivers and teams and never removes them | lines 56-112 | confirmed |
| 6 | `TrackShapeRepositoryTests` has a helper "for comparing points" (issue) — its helper `CreateCompleteRecorder` fills a recorder with straight samples, a loop `StoreTestShape` and `TracksControllerTests` (173, 205) repeat | the files | refuted |
| 7 | Every test of `TrackShapeRepositoryTests` tests `TrackShapeStorage` or `TrackService`; none the repository | the file | confirmed |
| 8 | `SessionTypeExtensionsTests` needs `[DataRow]` (issue) — already done in #792 | `cd6662a` | refuted |
| 9 | Before #667 the controller sent `IsLiveSession` only on change; the timer ticks every 1000 ms | `git show 656f906`; `TimerManager.cs:13,18` | confirmed |
| 10 | `ExecuteAsync` has no catch: a failed send is caught and logged in `SendToConnectionAsync`, and `Broadcast` sends again once `PendingSend` completed. `RecordingHubContext.SetSendResult` (thread-safe dictionary) makes sends fault | `LivePositionsBroadcaster.cs`; `RecordingHubContext.cs:45,155` | confirmed |
| 11 | Pit lane removal: `PairFrame` drops a car off the race track from both crossing sets; without that, a pit lane pass across the line counts as a crossing (the existing pit test passes mid-lap and does not isolate it). A negative lap distance rising to 0 counts no crossing | `TrackShapeRecorder.cs`, `TrackShapeRecorderAddLapDataCarBackFromPitLaneCountsNoLap` | confirmed |

## Acceptance criteria

- AC1: `PacketProcessorTrackShapeTests`: no `new F1ServerDbContext()`, no `Console.Write*`, no loop in a test body,
  no `Assert.IsTrue(...All(...))`; class comment states the rates of fact 4; drivers and teams it adds are removed in
  `[ClassCleanup]`.
- AC2: `TrackShapeBuilderTests` checks the point height with a specific assert naming the offending point indexes.
- AC3: One shared helper builds complete straight recorders; no loop in a `TracksControllerTests` test body.
- AC4: One act per test in `LivePositionsBuilderTests` and `LiveSessionHubTests`.
- AC5: `TrackShapeStorage` and `TrackService` tests live in `Service/TrackShapeStorageTests.cs` and
  `Service/TrackServiceTests.cs`; `Repositories/TrackShapeRepositoryTests.cs` is deleted.
- AC6: A controller test waits for two `IsLiveSession` messages with unchanged state.
- AC7: A broadcaster test: the started loop survives a faulted send, logs it once and sends the next snapshot.
- AC8: Recorder tests: flashback drop below half the track counts no crossing; a negative out-lap distance rising past 0
  counts no crossing; a pit lane pass across the line counts no lap.
- AC9: Suite green, analyzer gate clean.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | check: `grep -rn "new F1ServerDbContext()\|Console\.Write" F1Server.Tests` empty; `PacketProcessorReplayRecordedSessionStoresNoShapeAndBuildsOutlineAsync`, `PacketProcessorReplayAfterShapeDeleteRecordsShapeAgainAsync` green alone and in the full suite | `Runtime/PacketProcessorTrackShapeTests.cs` |
| AC2 | check: `TrackShapeBuilderBuildDenseLapPointsFollowTheDrivenLine` green, Reviewer reads the assert | `Service/TrackShapeBuilderTests.cs` |
| AC3 | check: `TracksControllerGetTrackShapeReturnsPoints`, `TracksControllerGetLatestTrackShapeReturnsPoints` green | `WebApi/Controllers/TracksControllerTests.cs` |
| AC4 | `LivePositionsBuilderIsDueFirstPacketReturnsTrue`, `LivePositionsBuilderIsDueAfterFlashbackReturnsTrue`, `LiveSessionHubUnsubscribeLivePositionsKeepsInactiveEntryAsync` | `Service/LivePositionsBuilderTests.cs`, `WebApi/LiveSessionHubTests.cs` |
| AC5 | check: the nine moved tests green under their unchanged names | `Service/TrackShapeStorageTests.cs`, `Service/TrackServiceTests.cs` |
| AC6 | `LiveSessionControllerGetUnchangedStateBroadcastsLiveSessionOnEveryTick` | `WebApi/Controllers/LiveSessionControllerTests.cs` |
| AC7 | `LivePositionsBroadcasterStartFaultedSendKeepsSendingAsync` | `WebApi/LivePositionsBroadcasterTests.cs` |
| AC8 | `TrackShapeRecorderAddLapDataFlashbackWithinLapCountsNoCrossing`, `TrackShapeRecorderAddLapDataNegativeLapDistanceOnOutLapCountsNoCrossing`, `TrackShapeRecorderAddLapDataPitLaneAcrossStartLineCountsNoLap` | `Service/TrackShapeRecorderTests.cs` |
| AC9 | CI: step 7 gate stamp (*Test (project)*, *Analyzer gate*, *Format check*) | — |

## Approach

New and split tests carry this plan's id; moved or refactored tests keep names and categories. Every assert has a message.

- **PacketProcessorTrackShapeTests:** seed data via `SeedDataRepository` from `RepositoryFactory`; added game ids kept
  in static sets; `[ClassCleanup]` removes them (`RemoveWhere`), clears both caches, resets the flag. Sessions the
  replays store stay, like every replay test class. `GetOrAddTrack` becomes a lookup asserting the track exists.
  `ReplayRecording` takes the `F1ServerApplicationData`; the first test uses it. Line 323 removed; line 386 becomes
  `TestContext.WriteLine` (property like `FastestLapPerSessionCacheTests`). Lines 314-315: offender car indexes,
  `Assert.IsEmpty` naming them.
- **TrackShapeBuilderTests:** offending `PointIndex` list, `Assert.IsEmpty` naming them.
- **Shared recorder:** `TrackShapeTestData.CreateCompleteRecorder` (samples every meter, X = startX + distance, Y = Z =
  0, asserts `IsComplete`); `StoreTestShape`, `TracksControllerTests` and the moved tests use it.
- **LivePositionsBuilderTests:** private `CountSnapshots` replays one second at a given rate; the flashback test splits.
- **LiveSessionHubTests:** subscribe test asserts registration only; new unsubscribe test subscribes in arrange.
- **Move:** five `TrackShapeStorage*` tests with `TrackLength`, `GameVersionDbId` to the new class; four `TrackService*`
  tests to `TrackServiceTests`, `ControllerTestData.AddGameVersion` replacing the private `AddGameVersion`.
- **AC6:** `WaitForMessages("IsLiveSession", "all", 2, BroadcastTimeout)`; both carry `true` and the id.
- **AC7:** connection A faulted, `StartAsync`, snapshot 1, wait for A's first message, then `SetSendResult(A,
  Task.CompletedTask)`, snapshot 2, wait for two; assert second is `AreSame`, one `FailedEvent`, `ExecuteTask` running
  before `StopAsync`.
- **AC8** (track 5000 m, car 0): flashback — cross once, drive to 4799, then 4000 and on across the line: 1 lap.
  Negative — `OutLap` -300 to -3, then 0 to 5007: 0 laps. Pit — cross once, drive to 4900, a `Pitting` frame at 4950,
  `OutLap` at 200: 0 laps.

Mutation checks (Tester, scratch worktree, each test must fail): AC6 on the controller of `656f906^`; AC7 without
the `LivePositionsBroadcastFailed` call; AC8 flashback with `> halfTrackLength` as `> 0`, pit without the two `Remove`
calls in `PairFrame`. AC8 negative pins current behavior.

Early draft PR: no

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.Tests | files of *Test files*, `Data/TrackShapeTestData.cs`, new `Data/SeedDataRepository.cs` | as *Approach* |

## Signatures (for the Dev's skeleton)

Test helpers only; tier `tests` has no skeleton step.

- `public static TrackShapeRecorder CreateCompleteRecorder(long trackDbId, int trackLength, float startX = 0f)` on `TrackShapeTestData`
- `public sealed class SeedDataRepository : DriverRepository` with `public SeedDataRepository(F1ServerDbContext dbContext)` and `public List<IDictionary<string, object?>> GetSeedData(Type entityType)`
- `[ClassCleanup] public static void ClassCleanup()` on `PacketProcessorTrackShapeTests`

## Test files

All under `F1Server.Tests/`: `Runtime/PacketProcessorTrackShapeTests.cs`, `Service/TrackShapeBuilderTests.cs`,
`WebApi/Controllers/TracksControllerTests.cs`, `Service/LivePositionsBuilderTests.cs`, `WebApi/LiveSessionHubTests.cs`,
`Service/TrackShapeStorageTests.cs` (new), `Service/TrackServiceTests.cs`, `Repositories/TrackShapeRepositoryTests.cs`
(deleted), `WebApi/Controllers/LiveSessionControllerTests.cs`, `WebApi/LivePositionsBroadcasterTests.cs`,
`Service/TrackShapeRecorderTests.cs`, `Data/TrackShapeTestData.cs`, `Data/SeedDataRepository.cs` (new).

Existing test code that calls a changed signature: `ReplayRecording` (Tester). No production signature changes.

Files no unit test can cover: none.

## Areas

none

## Documentation updates

none: `SeedDataRepository` is a helper, not a reusable double for *Test doubles*.

## Architecture check

No guarantee touched; tests reach the database only through `RepositoryFactory`.

## Security considerations

- [x] no limits
- [x] none

## Decision records

- none: no decision beyond the obvious fix

## Out of scope / follow-ups

- The options-based `F1ServerDbContext` constructions in the three context tests (fact 1).
- Counting the negative-to-positive passage as a crossing would be a behavior change, not made here.
