# Plan: LapDataProcessor: avoid sorting and allocating the race order on every lap data packet

Source: Issue #702
Tier: standard — the race branch of `UpdateSessionInformation` gets new control flow (a cheap order check before the LINQ chain) in production code, with the resulting time table unchanged; no security control is involved.
Security areas touched: none

## Problem / root cause

`F1Server.Service/Processors/LapDataProcessor.cs`, `UpdateSessionInformation` (lines 91–109): in a race session
every lap data packet filters, sorts and copies `Drivers` into a new `List<int>` (lines 94–97) and only then
compares it with `TimeTable` (line 102). The comparison avoids replacing the reference, not the allocation.
The order changes only on an overtake, so almost every packet allocates for nothing.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The race branch runs the Where/OrderBy/Select/ToList chain on every lap data packet and replaces `TimeTable` only when `SequenceEqual` fails | `LapDataProcessor.cs` 92–108; called from `Process` line 698 for every packet with participants and a current session | confirmed |
| 2 | When no driver has `CarPosition > 0`, the race branch does not return but falls through to the grid/car position block | `LapDataProcessor.cs` 99 (`if (carPositionOrder.Count > 0)` holds the `return`) | confirmed |
| 3 | `TimeTable` is a `List<int>` replaced by reference; `Drivers` is a `List<ILiveDriverData>` exposing `ArrayIndex` and `CarPosition` | `F1Server.Data/LiveSessionData.cs` 77, 82; `F1Server.Core/Interfaces/ILiveDriverData.cs` 15, 35 | confirmed |
| 4 | The broadcast side copies `TimeTable` while the packet thread replaces it | `F1Server.WebApi/Controllers/LiveSessionDataController.cs` 106 (`[.. liveSessionData.TimeTable]`) | confirmed |
| 5 | The issue's test "unchanged order keeps the same list instance (`AreSame`)" shows no allocation | `LapDataProcessorTests.LapDataProcessorRaceUnchangedCarPositionsKeepTimeTableInstance` (line 713) exists and passes on today's code, which allocates on every packet; the allocation is shown by a test of the new check instead (AC2) | refuted |
| 6 | Tests for an overtake (`LapDataProcessorRaceCarPositionsUpdateExistingTimeTable`, line 679) and for practice ordering (`LapDataProcessorGridPositionsBuildTimeTable`, `LapDataProcessorCarPositionsBuildTimeTable`) already exist | `LapDataProcessorTests.cs` 640, 679, 769 | confirmed |
| 7 | `IsRace()` returns `true` only for `Race`, `Race2`, `Race3`; `Sprint` (100) is never sent by the game | `F1Server.Core/Utils/SessionTypeExtensions.cs` 17–22; `docs/areas/sessions.md` 108 | confirmed |
| 8 | `Sprint` is assigned only to view data | `SprintRaceDetector.MarkSprintRaces` line 31 (called from `SessionService` 145/215/410 and `ChampionshipService` 833) and `ChampionshipService` 800; the issue names `SessionService`/`ChampionshipService`, the assignment itself is in `SprintRaceDetector` (location corrected) | confirmed |
| 9 | `SessionTypeExtensionsTests` has two `[TestMethod]`s with three asserts each, no `[DataRow]` | `F1Server.Tests/SessionTypeExtensionsTests.cs` 17–34 | confirmed |
| 10 | `F1Server.Tests` sees `internal` members of `F1Server.Service` | `F1Server.Service/Runtime/PacketProcessor.cs` 24 (`InternalsVisibleTo("F1Server.Tests")`) | confirmed |
| 11 | `GC.GetAllocatedBytesForCurrentThread()` reports a difference of 0 around a call of an allocation-free method once it has run before (JIT warm-up) | to verify: the Tester, when the AC2 test runs green in step 6; a non-zero value on the finished helper goes back to the Lead | unverified |

## Acceptance criteria

- AC1: The new check `IsTimeTableInCarPositionOrder` returns `true` exactly when every `TimeTable` entry belongs to a
  driver with `CarPosition > 0`, those positions are strictly increasing, and the entry count equals the number of
  drivers with `CarPosition > 0` (at least one); otherwise `false` — among them an overtake, a listed car whose
  position became 0, a positioned car missing from the table, an unknown array index, two entries with the same
  position, an empty table, and no driver with a position.
- AC2: The check allocates no managed memory, for a `true` and for a `false` result.
- AC3: The race time table is the same as today's: an overtake gives the new order; an unchanged order keeps the same
  `List<int>` instance; a car whose position became 0 is removed; `Race2` and `Race3` behave like `Race`; two drivers
  sharing a position (check `false`, LINQ result equal to the table) keep the instance; a race without any positions
  still falls through to the grid/car position block.
- AC4: `IsRace()` keeps its return values (`true` for `Race`, `Race2`, `Race3`; `false` for `Sprint`, `Unknown`,
  `Practice1`, `Qualifying1`), and its XML summary says it covers the race session types the game sends and that
  `SessionType.Sprint`, a classification of view data only, is intentionally not included.
- AC5: The existing tests of `LapDataProcessorTests` and `SessionHistoryProcessorTests` stay unchanged and pass.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `LapDataProcessorTimeTableInCarPositionOrderReturnsTrue`; `LapDataProcessorTimeTableNotInCarPositionOrderReturnsFalse` (`[DataRow]` per false case of AC1) | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC2 | `LapDataProcessorTimeTableOrderCheckAllocatesNothing` (`[DataRow]` for a true and a false case; one warm-up call, then `GC.GetAllocatedBytesForCurrentThread()` before and after the call, difference 0) | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC3 | existing `LapDataProcessorRaceCarPositionsUpdateExistingTimeTable`, `LapDataProcessorRaceUnchangedCarPositionsKeepTimeTableInstance`, `LapDataProcessorRaceWithoutPositionsKeepTimeTableEmpty`; new `LapDataProcessorRaceCarWithoutPositionIsRemovedFromTimeTable`, `LapDataProcessorRaceSessionTypesFollowCarPositions` (`[DataRow]` `Race2`, `Race3`: overtake order and kept instance), `LapDataProcessorRaceSharedCarPositionKeepsTimeTableInstance` — the new ones pass on today's code, so they are deferred from step 5 to step 6 | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC4 | `SessionTypeExtensionsIsRaceWithRaceTypesReturnsTrue` and `SessionTypeExtensionsIsRaceWithNonRaceTypesReturnsFalse` rewritten with `[DataRow]` (true: `Race`, `Race2`, `Race3`; false: `Sprint`, `Unknown`, `Practice1`, `Qualifying1`) — pass today, written in step 6; the summary text: check by the Reviewer | `F1Server.Tests/SessionTypeExtensionsTests.cs` |
| AC5 | check: the Reviewer confirms the diff changes no existing method of `LapDataProcessorTests.cs` or `SessionHistoryProcessorTests.cs`; CI: the suite in *Test with coverage* | — |

## Approach

1. Add `internal static bool IsTimeTableInCarPositionOrder(List<int> timeTable, List<ILiveDriverData> drivers)` to
   `LapDataProcessor` (region *Static methods*, before the instance methods). No LINQ, no `foreach` over an
   interface, no lambdas: `for` loops with indexers only.
   - First count the drivers with `CarPosition > 0`; return `false` when the count is 0 or differs from
     `timeTable.Count` (fact 2: this keeps the no-position fall-through on today's path).
   - Then walk `timeTable`; for each array index take the `CarPosition` of the **first** driver with that
     `ArrayIndex` (private static `GetCarPosition(List<ILiveDriverData> drivers, int arrayIndex)`, 0 when absent);
     return `false` when it is not `> 0` or not greater than the previous one.
   - Why `true` implies equality with the LINQ result: strictly increasing positions mean the entries hit distinct
     drivers, the count makes them all positioned drivers, and their order is the unique sort by position. Ties and
     duplicate array indices only make the check `false`, which falls back to today's code.
2. `UpdateSessionInformation`, race branch: `if (IsTimeTableInCarPositionOrder(...)) { return; }` before the
   existing chain; the chain, `SequenceEqual`, the replacement and the `return` stay as they are. `TimeTable` is still
   replaced by reference, never mutated (fact 4).
3. `SessionTypeExtensions.IsRace`: extend the `<summary>` as AC4 says; code unchanged.

Splitting the check out of `UpdateSessionInformation` keeps that method's cognitive complexity (S3776) and length
(RH2008) where they are. The race-branch comment above the chain says the chain runs only when the order changed.

Early draft PR: no

## Options considered

- **Nested-loop check before the chain (chosen):** the issue's design; `Drivers` holds at most 22–24 entries, so
  O(n²) costs less than one sort plus allocation.
- **Lookup from `ArrayIndex` to `CarPosition` (dictionary or array per packet):** lost — a dictionary allocates
  every packet, which is what the issue removes; a cached array would need invalidation when `Drivers` changes.
- **Dirty flag set wherever a `CarPosition` changes:** lost — positions are written in `LapDataProcessor` 222/329
  and `ParticipantRuntimeData` 224/325, and `Drivers` grows in `ParticipantsProcessor` 390; every writer would have
  to set it, and a missed one leaves a stale table, while the check derives the answer from the data itself.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Processors/LapDataProcessor.cs` | new check and private lookup; race branch returns early |
| `F1Server.Core` | `Utils/SessionTypeExtensions.cs` | XML summary of `IsRace` |
| `F1Server.Tests` | `Processors/LapDataProcessorTests.cs`, `SessionTypeExtensionsTests.cs` | new tests; the two `IsRace` tests rewritten |

## Signatures (for the Dev's skeleton)

- `internal static bool IsTimeTableInCarPositionOrder(List<int> timeTable, List<ILiveDriverData> drivers)` in
  `LapDataProcessor` (`F1Server.Service/Processors/LapDataProcessor.cs`); XML doc with both `<param>`s and
  `<returns>`. The private `GetCarPosition` is the Dev's in step 6.

## Test files

- `F1Server.Tests/Processors/LapDataProcessorTests.cs` (new tests only; drivers built with `LiveDriverData` as the
  existing race tests do).
- `F1Server.Tests/SessionTypeExtensionsTests.cs` (two methods rewritten with `[DataRow]`, Tester).

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: none.

## Areas

none (no change in behavior; `docs/areas/sessions.md` 108 already states that type `100` never comes from the game).

## Documentation updates

none — `docs/ARCHITECTURE.md` and `docs/areas/live-session.md` 57 describe the running order, not how it is computed;
no area document lists the check. The PR's release-notes label is the orchestrator's (performance).

## Architecture check

The processing thread still never waits and only replaces the `TimeTable` reference (`docs/ARCHITECTURE.md` 153);
the live push, the hub and multi-database access are untouched. No guarantee of `.squad/project.md` is affected.

## Security considerations

- [x] No limits.
- [x] Exceptions reaching a user: none — the check only reads in-memory lists; `Process` keeps its catch.

## Decision records

- none: no decision beyond the obvious fix (the rejected options above are routine and touch no guarantee).

## Out of scope / follow-ups

- A race without any car position still runs the chain (it yields an empty list and falls through, fact 2); this
  happens only before the first positions arrive and is kept for identical behavior.

## Challenge notes

Devil's Advocate, mode plan, issue #702 (`/home/user/F1-Telemetry/specs/issue-702/plan.md`)

The plan holds up. I checked these points against the code:

- **Root cause confirmed.** In `/home/user/F1-Telemetry/F1Server.Service/Processors/LapDataProcessor.cs`, lines 92–108 run the Where/OrderBy/Select/ToList chain on every packet. `SequenceEqual` (line 102) only stops the reference being replaced. The `return` sits inside `if (carPositionOrder.Count > 0)` (line 99), so a race with no positions falls through to the grid/car position block. That is fact 2, and the check's "count 0 means false" rule keeps it.
- **Same result as today.** A `true` from the check cannot differ from the LINQ result. Strictly increasing positions force distinct array indices. The count check then forces those entries to be exactly the positioned drivers, in sort order. A tie, a duplicate `ArrayIndex` or an unpositioned first match only makes the check `false`, which falls back to today's chain and `SequenceEqual`. So "same instance on a tie" (AC3) holds.
- **Nothing in the time table is mutated.** `TimeTable` is still only replaced by reference (`LiveSessionDataController.cs` 106 copies it). `SessionHistoryProcessor.cs` 508–511 returns early for races, so no second writer touches the race table.
- **Need and scope are right.** It is a real wasted allocation and is not covered by any decision record. Changing only the `IsRace` doc comment matches the issue. Refuting the issue's claim that the `AreSame` test proves no allocation (fact 5) is correct: test 713 already passes on today's code.
- **The AC2 allocation test is workable.** `F1Server.Tests/TestInitializer.cs` 7 sets `[assembly: DoNotParallelize]`. `GC.GetAllocatedBytesForCurrentThread()` counts only the current thread. Coverlet ("XPlat Code Coverage", `.squad/stack.md` 62) records hits into a static array, so after the warm-up call it should not allocate. The plan already lists this as unverified fact 11 and gives the Tester a route back to the Lead.
- **Tier standard is right.**

Objections:

1. `minor`: Approach step 1 puts the check in a region called *Internal static methods*. No file in `F1Server.Service` uses that name; the existing names are `Static methods` (4 uses), `Methods` and `Private methods`. This is wording only and the Dev can follow it without a plan change. Instruction for the Dev: put `IsTimeTableInCarPositionOrder` and the private `GetCarPosition` in a `#region Static methods` (`#endregion // Static methods`), placed before the existing `#region Private methods` in `LapDataProcessor`, following AGENTS.md's order (static methods before instance methods).
