# Plan: Sector times of 60 seconds or more are wrong for F1 2023 and later

Source: Issue #704
Tier: standard — a bug fix that changes the sector times the live data and the stored laps hold (behavior), with no
security control created, changed or removed.
Security areas touched: none

## Problem / root cause

From F1 2023 on, the Lap Data and Session History packets send each sector time as a millisecond part (`uint16`) and a
whole-minute part (`uint8`). The converters read both, but the processors use only the millisecond part:

- `F1Server.Service/Processors/LapDataProcessor.cs`, `GetLapData2023` (lines 411-425) copies
  `lapData2023.Sector1Time` / `Sector2Time` into `IndependentLapData`. From there the value reaches the live fastest
  sectors (`IsFastestSectorOne`/`Two`, lines 282-321), the current lap entity (`UpdateCurrentLap`, lines 471-472) and,
  through the lap entity, the derived sector 3 (`CheckLapIsCompleted`, line 438: lap time − sector 1 − sector 2, so a
  missing minute lands in sector 3).
- `F1Server.Service/Processors/SessionHistoryProcessor.cs` reads `lapData.Sector1Time`/`Sector2Time`/`Sector3Time`
  (`ILapHistoryDataBase`, `ushort`) not only in `UpdateSingleLap` (lines 117, 127-129) but also in
  `UpdateFinishedLap` (201-203, 210-212, 218-220), `CreateLap` (252, `ValidateLapTimes`), `RefreshStoredLap`
  (284-286, 294-296) and `InsertLap` (320-322). The minutes of `ILapHistoryData2023` are read nowhere.

Related defect found on the way (in scope, same cause): the history packet also sends `Sector3TimeMinutes`
(`ILapHistoryData2023`, read by `PacketToSessionHistoryData.cs` line 460); the issue names only sectors 1 and 2, but
sector 3 of a history lap is wrong the same way. The plan fixes all three history sectors.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The converters fill ms and minute parts for 2023+ lap data and lap history | `PacketToLapData.cs` 414-426; `PacketToSessionHistoryData.cs` 432-460 (minutes for all three sectors when `ILapHistoryData2023`) | confirmed |
| 2 | No code outside `F1Server.Core` reads `Sector*TimeMinutes` | `grep -rn` for `Sector1TimeMinutes` and `Sector2TimeMinutes` in `*.cs` outside Core and Tests: no hit | confirmed |
| 3 | `GetLapData2023` ignores the minutes; it serves 2023-2026 | `LapDataProcessor.cs` 419-420, dispatch line 550 | confirmed |
| 4 | `LapData2024/2025/2026` derive from `LapData2023`; `SessionHistoryLapData2024/2025/2026` from `SessionHistoryLapData2023` (so `is ILapData2023` / `is ILapHistoryData2023` holds for all four years) | class declarations in `F1Server.Core/Packets/Data/F1-202x/` | confirmed |
| 5 | `SessionHistoryLapData2021/2022` do not implement `ILapHistoryData2023` | `SessionHistoryLapData2021.cs`, `2022.cs` line 8 | confirmed |
| 6 | Every in-memory and stored target is `uint` already: `IndependentLapData.Sector1-3Time`, `LiveDriverData`/`LiveSessionData.FastestSector1-3`, their view data, `ISessionRuntimeData.FastestSector1/2`, `LapEntity.Sector1-3Time`, `ValidateLapTimes` parameters | `IndependentLapData.cs` 19-25, `LiveDriverData.cs` 48-54, `LiveSessionData.cs` 51-63, `LiveDriverDataViewData.cs` 60-65, `LiveSessionDataViewData.cs` 70-80, `LapEntity.cs` 49-59, `ParticipantRuntimeData.cs` 458; so no type widening, no migration | confirmed |
| 7 | The issue's "compute locals at the top of `UpdateSingleLap`" does not reach the other reads: `UpdateFinishedLap`, `CreateLap`, `RefreshStoredLap`, `InsertLap` receive `lapData` and read the ms parts themselves | `SessionHistoryProcessor.cs` 191-359; the issue's step 2 alone is not sufficient | confirmed |
| 8 | The largest combined value (255 min, 65 535 ms) is 15 365 535 and fits `uint`; `ushort * 60000` is computed in `int` without overflow | arithmetic; minute part is `uint8` in every 2023-2026 spec | confirmed |
| 9 | Pre-2023 years are unaffected: 2019 sends seconds as `float` (`GetLapData2019` multiplies by 1000), 2020-2022 send `uint16` ms only | `LapDataProcessor.cs` 335-399; `docs/F1 2022 Telemetry.md` | confirmed |
| 10 | The live web app formats sector times of 60 s or more as `mm:ss.fff` | `F1ServerApp/src/app/data/driverviewdata.ts` 80-100 | confirmed |
| 11 | The fastest-lap view formats sector times as seconds and milliseconds only (`TimeLiteral`, `FastestLapPerSessionCache.cs` line 22), so 65 100 ms is shown as `05.100` | `TimeSpan` custom format `ss` is the seconds component; separate defect, see *Out of scope* | confirmed |
| 12 | `SessionHistoryProcessor`'s constructor clears `LapRepositoryCache`, so a lap stored before the processor is created reaches `CreateLap` → `RefreshStoredLap` | `SessionHistoryProcessor.cs` 35, 255-262 | confirmed |
| 13 | `docs/F1 2023 Telemetry.md` line 747 names the sector 2 minute field `m_sector1TimeMinutes` (copy typo); the converter reads by position and is correct | doc line 747 vs. `PacketToSessionHistoryData.cs` 449; doc fix below | confirmed |

## Acceptance criteria

Times below are written `m:ss.fff` = minute part and millisecond part as the packet sends them.

- AC1: For F1 2023, 2024, 2025 and 2026, a Lap Data packet with sector 1 = 1 min + 5 100 ms and sector 2 = 0 min +
  30 000 ms gives 65 100 ms as the driver's and the session's fastest sector 1 and as `Sector1Time` of the current lap
  entity; sector 1 = 1 min + 0 ms gives 60 000 ms (exactly one minute: the millisecond part alone is 0, which
  `CheckFastestLapTimes` skips today).
- AC2: For F1 2023-2026, after AC1's packet a later Lap Data packet of the same driver with sector 1 = 0 min +
  30 000 ms makes 30 000 ms the driver's and the session's fastest sector 1.
- AC3: For F1 2023-2026, when the next lap's Lap Data packet finishes a live-recorded lap whose sector 1 was
  1 min + 5 100 ms and sector 2 30 000 ms, the lap's `Sector3Time` is the last lap time − 65 100 − 30 000.
- AC4: For F1 2023-2026, a Session History packet with a lap unknown to the runtime data and the database, all valid
  flags set, sector 1 = 1 min + 5 100 ms, sector 2 = 0 min + 30 000 ms, sector 3 = 1 min + 2 000 ms and lap time
  157 100 ms inserts the lap with 65 100 / 30 000 / 62 000 ms, and those are the driver's and session's fastest
  sectors; processing the same packet again leaves the stored row unchanged (`UpdateFinishedLap` compares the
  combined values).
- AC5: For F1 2023-2026, a lap stored in the database with the millisecond parts only (5 100 / 30 000 / 2 000) and not
  cached is corrected to 65 100 / 30 000 / 62 000 ms by a Session History packet with AC4's times
  (`RefreshStoredLap`).
- AC6: For F1 2023-2026, a lap the participant runtime data still holds gets AC4's combined sector times from a
  Session History packet (`UpdateSingleLap`), and a second history lap with sector 1 = 0 min + 30 000 ms makes
  30 000 ms the fastest sector 1.
- AC7: Lap history data without minute parts (F1 2021, 2022) keeps its millisecond values; `LapHistoryTimes` of a
  2023+ lap combines all three sectors; the largest parts (255 min, 65 535 ms) give 15 365 535 ms.
- AC8: The existing tests pass unchanged (2019-2022 lap data rows of `LapDataProcessorFlyingLapUpdatesLiveData`
  included).

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `LapDataProcessorSectorWithMinutesUpdatesLiveData` (`[DataRow]` per year 2023-2026 × {1 min + 5 100 → 65 100, 1 min + 0 → 60 000}) | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC2 | `LapDataProcessorFasterSectorAfterSectorWithMinutesIsFastest` (`[DataRow(2023)]`…`[DataRow(2026)]`) | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC3 | `LapDataProcessorFinishedLapWithSectorMinutesHasCorrectSectorThree` (`[DataRow]` 2023-2026) | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC4 | `SessionHistoryProcessorUnknownLapWithSectorMinutesIsStoredCombined` (`[DataRow]` 2023-2026) | `F1Server.Tests/Processors/SessionHistoryProcessorTests.cs` |
| AC5 | `SessionHistoryProcessorStoredLapIsCorrectedWithSectorMinutes` (`[DataRow]` 2023-2026) | `F1Server.Tests/Processors/SessionHistoryProcessorTests.cs` |
| AC6 | `SessionHistoryProcessorRuntimeLapGetsSectorMinutes` (`[DataRow]` 2023-2026) | `F1Server.Tests/Processors/SessionHistoryProcessorTests.cs` |
| AC7 | `LapHistoryTimesWithoutMinutesKeepsMilliseconds` (`[DataRow]` 2021, 2022), `LapHistoryTimesWithMinutesCombinesAllSectors` (`[DataRow]` 2023-2026), `SectorTimeConverterLargestPartsDoNotOverflow` | `F1Server.Tests/Processors/LapHistoryTimesTests.cs`, `F1Server.Tests/Processors/SectorTimeConverterTests.cs` |
| AC8 | `CI: the full Test run` — existing suite, no new test | — |

Each new test carries `[TestCategory("ACn")]`. The lap data years are built the way `CreateFlyingLapData` builds them
(a year switch in a helper, `[DataRow]` for the year, no branching in the test); the history years by a helper that
returns `SessionHistoryData2023`…`2026` with the matching `SessionHistoryLapData202x`. All tests fail on the unfixed
head (AC1-AC6 see the millisecond part only; AC7's tests do not compile until the skeleton exists).

## Approach

1. **Shared helper** `SectorTimeConverter.ToMilliseconds(millisecondsPart, minutesPart)` returns
   `(uint)(minutesPart * 60000) + millisecondsPart` — the one place the combination lives (used by both processors).
2. **Lap Data:** `GetLapData2023` sets `Sector1Time`/`Sector2Time` of `IndependentLapData` through the helper. Nothing
   else in `LapDataProcessor` changes; the fastest sectors, the lap entity and the derived sector 3 follow from it.
3. **Session History:** new `LapHistoryTimes`, built once per lap at the top of `UpdateSingleLap` from the
   `ILapHistoryDataBase`: `LapTime`, `Sector1Time`-`Sector3Time` (`uint`, minutes added through the helper when the lap
   data `is ILapHistoryData2023`, the millisecond part otherwise) and `IsLapTimeCompleteValid`. `UpdateSingleLap` reads
   only it; the private methods `UpdateFinishedLap`, `CreateLap`, `RefreshStoredLap` and `InsertLap` take
   `LapHistoryTimes lapTimes` in place of their `ILapHistoryDataBase lapData` parameter (same position, same count)
   and read every lap and sector time from it, so no read of the raw `ushort` part is left in the processor
   (Reviewer check: `grep -n "lapData\.Sector" F1Server.Service/Processors/SessionHistoryProcessor.cs` finds nothing).
4. Packet data classes, interfaces and converters stay unchanged (issue, *Required changes* 3).
5. Already stored wrong laps are not migrated: the minutes are not recoverable from the database. A lap is corrected
   only if the game still sends its history (AC5).

No new user-visible output (the existing fields carry correct values).

Early draft PR: no

## Options considered

- **The issue's approach — locals at the top of `UpdateSingleLap`:** lost; the raw parts are also read in four other
  methods that receive `lapData` (fact 7), so the locals would leave the insert, refresh and comparison paths wrong.
- **Per-sector getters (`GetSector1Time(ILapHistoryDataBase)` …) called at each read site:** lost; 15 call sites, the
  same three-line block in four methods, and a future read site can still use the raw part.
- **A default interface member on `ILapHistoryDataBase` / `ILapData2023` in `F1Server.Core`:** lost; the issue rules
  out changing the packet data types, and it puts processing semantics into the parser layer.
- **Chosen:** one `LapHistoryTimes` value built once per lap and passed down, plus one shared combine helper.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Processors/SectorTimeConverter.cs` | new |
| `F1Server.Service` | `Processors/LapHistoryTimes.cs` | new |
| `F1Server.Service` | `Processors/LapDataProcessor.cs` | `GetLapData2023` uses the helper |
| `F1Server.Service` | `Processors/SessionHistoryProcessor.cs` | reads from `LapHistoryTimes`; four private signatures |
| `F1Server.Tests` | the four test files of *Test files* | new tests |
| `docs` | `areas/sessions.md`, `areas/live-session.md`, `F1 2023 Telemetry.md` | see *Documentation updates* |

## Signatures (for the Dev's skeleton)

`F1Server.Service/Processors/SectorTimeConverter.cs` (namespace `F1Server.Service.Processors`):

- `internal static class SectorTimeConverter`
- `internal static uint ToMilliseconds(ushort millisecondsPart, ushort minutesPart)`

`F1Server.Service/Processors/LapHistoryTimes.cs` (namespace `F1Server.Service.Processors`):

- `internal sealed class LapHistoryTimes`
- `public LapHistoryTimes(ILapHistoryDataBase lapData)`
- `public uint LapTime { get; }`
- `public uint Sector1Time { get; }`
- `public uint Sector2Time { get; }`
- `public uint Sector3Time { get; }`
- `public bool IsLapTimeCompleteValid { get; }`

Private changes, no skeleton declarations: in `SessionHistoryProcessor` the first parameter of `UpdateFinishedLap`,
`CreateLap` and `InsertLap` and the second of `RefreshStoredLap` becomes `LapHistoryTimes lapTimes` (XML `<param>`
updated); `UpdateSingleLap` keeps its signature. Checked against the *Analyzer gate*: no nested type, at most four
parameters, no keyword names, one type per file, regions `Constructors` / `Properties` / `Methods`.

## Test files

- `F1Server.Tests/Processors/LapDataProcessorTests.cs` (extend)
- `F1Server.Tests/Processors/SessionHistoryProcessorTests.cs` (extend)
- `F1Server.Tests/Processors/LapHistoryTimesTests.cs` (new)
- `F1Server.Tests/Processors/SectorTimeConverterTests.cs` (new)

Existing test code that calls a changed signature: none (the changed members are private; existing history tests set
no minute part, so their 2025 lap data gives the same values — kept unchanged).

Files of the change no unit test can cover: none.

## Areas

- `docs/areas/sessions.md` (2560 words, +20 words): the lap's sector times include the separately sent minute part.
- `docs/areas/live-session.md` (1863 words, +20 words): unit of the sector and lap time fields.

## Documentation updates

All by the Dev, once the code is green:

- `docs/areas/sessions.md`, *Laps* bullet (line 44, "the three sector times (ms)"): add that from F1 2023 on a sector
  time is the whole-minute part plus the millisecond part the game sends.
- `docs/areas/live-session.md`, *Live session data*: one bullet that lap and sector times (`currentLapTime`,
  `fastestSector1`-`3`, `fastestLap`, `fastestLapTime`) are milliseconds, from F1 2023 on including the whole-minute
  part.
- `docs/F1 2023 Telemetry.md` line 747: `m_sector1TimeMinutes; // Sector 2 whole minute part` →
  `m_sector2TimeMinutes; // Sector 2 whole minute part` (fact 13).
- `docs/ARCHITECTURE.md`: no change (sweep for "sector": no hit). No changelog file exists; the release-notes label is
  the orchestrator's. No `.squad/project.md` or *Test doubles* edit.

## Architecture check

Packet flow unchanged: converters → processors; the combination happens in the processors, which already map game
data to game-independent data. *One parser path per game year* is untouched (no converter change). No schema change,
so multi-database support is unaffected. Observability: the telemetry writer receives the corrected
`IIndependentLapData` values; no instrument changes.

## Security considerations

- [x] No limits: no new parsing; the combined value is bounded by fact 8.
- [x] Exceptions reaching a user-visible message: none.

## Decision records

- none: no decision beyond the obvious fix.

## Out of scope / follow-ups

- Follow-up issue (for the orchestrator): **"Fastest-lap view shows sector times of 60 s or more without the
  minute"** — body: `FastestLapPerSessionCache` formats `FastestLapSector1-3`, `FastestSector1-3`,
  `FastestHumanSector1-3` and the reference sector times with `ss\.fff` (`TimeLiteral`, line 22), which drops the
  minutes, so 65 100 ms is shown as `05.100`; `docs/areas/sessions.md` documents `ss.fff`. Affects every game year
  (2020-2022 can send up to 65.535 s). Proposal: format from one minute on as `m:ss.fff`, like `RaceTimeFormatter`,
  and update the area document and the web app if it appends `s`.
- PR note (issue, *Required changes* 4): for F1 2020-2022 the game cannot represent a sector above 65.535 s at all.
- Laps stored wrongly before this fix stay wrong unless the game resends their history (Approach 5).
