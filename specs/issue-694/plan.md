# Plan: Value assertions for uncovered packet converter paths

Source: Issue #694
Tier: tests — the diff adds and extends tests under `F1Server.Tests/` and the test documentation only; no production code changes.
Security areas touched: none
Plan size: five converters in up to eight game years, each needing its own criterion and test file; the issue fixes this scope.

## Problem / root cause

No bug: the converters in `F1Server.Core/Packets/PacketToObject` decode correctly, but many read sites have no value
assertion, so a shifted read goes unnoticed. The tests add value assertions to the paths the issue's items 1-5 name.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | No test calls `GetLapData` with game version 2019 (`ExtractSingleCarLapData2019`, 2019 dispatch never run) | grep of `F1Server.Tests` for 2019: only `PacketLengthValidationTests`, which skips lap data | confirmed |
| 2 | `PacketLapData2020Tests` asserts only type, version and car count; its sample holds one non-empty car | `F1Server.Tests/F1-2020/PacketLapData2020Tests.cs` | confirmed |
| 3 | No FinalClassification 2020 test exists; the 2021 test asserts type only; the float best-lap branch (`GameVersion == 2020`) is uncovered | `PacketToFinalClassification.cs:218-225`; `F1-2021/PacketFinalClassification2021Tests.cs` | confirmed |
| 4 | "`ExtractEventData2020` is never executed" | `PacketEvent2020Tests` runs its speed-trap branch on `F1-2020-Event-TopSpeed.packet` and asserts `TopSpeed`, `VehicleIndex`; only the penalty branch (`PacketToEventData.cs:187-239`) runs nowhere | refuted |
| 5 | Speed trap 2022+ "has no value assertions" | 2022-2025 event tests assert `TopSpeed` and `VehicleIndex`; `IsOverallFastestInSession`, `IsDriverFastestInSession`, `FastestVehicleIndexInSession`, `FastestSpeedInSession` (`PacketToEventData.cs:687-699`) are unasserted; the claim holds only for these four | refuted |
| 6 | "`*-Event-*` packets of 2021-2026" exist | 2026 has only `F1-2026-MelbourneRace-Event-SessionStart.packet` (SSTA, no details); true for 2021-2025 | refuted |
| 7 | "Fields that 2025 added" to SessionData | spec struct `PacketSessionData` of 2024 and 2025 identical (diff empty); `ConstData` both 724 bytes; 2025 decodes through `ExtractSessionData2024`; 2025 added none | refuted |
| 8 | 2026 adds 16 session reads after offset `F12025SessionSize` | `PacketToSessionData.cs:968-1065`; spec diff 2025→2026 | confirmed |
| 9 | 2026 spec adds `severity` to the Collision event; the converter does not decode it and the model has no property | `docs/F1 2026 Telemetry.md:439`; `PacketToEventData.cs:511-520`; no `Severity` in `F1Server.Core`; related gap, follow-up below | confirmed |
| 10 | Layout sizes: LapData 2019 41×20, 2020 53×22, 2022 43×22+2; CarStatus 2019 56×20; FinalClassification 2020/2021 1+37×22 | `ConstData.cs`, spec structs counted | confirmed |
| 11 | `ReadUnaligned<bool>` keeps the raw byte; a shifted read onto any non-zero neighbor still reads `true` | `PacketToLapData.cs:508` and similar | confirmed |
| 12 | FinalClassification 2020 maps `m_resultStatus` with the 2021 table: raw 4 (disqualified) → `DidNotFinish`, 5 (not classified) → `Disqualified`, 6 (retired) → `NotClassified`; raw 0-3 decode alike in both tables. Present before #666 (`aed297e^`: `MapResultStatus2021` for 2020); LapData 2020 uses `MapResultStatus2020` correctly | `PacketToFinalClassification.cs` `MapResultStatus` (`2020 or 2021 =>`); `ResultStatusMapper.cs`; `docs/F1 2020 Telemetry.md` `FinalClassificationData`; Tester's failing last-car test in step 6 | confirmed |

## Acceptance criteria

Each test builds or reads a packet and asserts **every** decoded property named; for multi-car packets the first and
the last car (index 0 and 19 or 21).

- AC1: LapData 2019 — every field of `LapData2019`.
- AC2: LapData 2020 — every field of `LapData2020`, best-lap and best-overall sector fields included.
- AC3: FinalClassification 2020 — `NumberOfCars` and every car field, `BestLapTimeInMs` from the float branch, all 8 entries of `TyreStintsActual` and `TyreStintsVisual`; `ResultStatus` with raw values 0-3 only (fact 12: raw 4-6 are the follow-up issue's).
- AC4: FinalClassification 2021 — from `F1-2021-FinalClassification.packet`: `NumberOfCars` and every field of the first and last classified car.
- AC5: EventData 2020 penalty — `EventType` and all seven penalty fields.
- AC6: EventData 2026 — one test per detailed event code (FTLP, RTMT, DRSD, TMPT, RCWN, PENA, SPTP, STLG, DTSV, SGSV, FLBK, BUTN, RDFL, OVTK, SCAR, COLL), asserting `EventType` and every property that code fills.
- AC7: Speed trap 2022 — the four unasserted fields of fact 5 from `F1-2022-Event-TopSpeed.packet`.
- AC8: LapData 2022 — every field of `LapData2022`, plus `TimeTrialPersonalBestCarIndex` and `TimeTrialRivalCarIndex`.
- AC9: CarStatus 2019 — every field of the 2019 car status, all four `TyresWear` and `TyreDamage` entries included.
- AC10: SessionData 2026 — every 2026 field of fact 8; zone arrays: start and end of the first and last entry of each.
- AC11: For one read site per item 1-5, adding `+ 1` to its offset makes a test of the same game year fail.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `PacketLapDataSyntheticFirstCar2019ExpectedValues`, `PacketLapDataSyntheticLastCar2019ExpectedValues` | `F1Server.Tests/F1-2019/PacketLapData2019Tests.cs` (new) |
| AC2 | `PacketLapDataSyntheticFirstCar2020ExpectedValues`, `PacketLapDataSyntheticLastCar2020ExpectedValues` | `F1Server.Tests/F1-2020/PacketLapData2020Tests.cs` |
| AC3 | `PacketFinalClassificationSyntheticFirstCar2020ExpectedValues`, `PacketFinalClassificationSyntheticLastCar2020ExpectedValues` | `F1Server.Tests/F1-2020/PacketFinalClassification2020Tests.cs` (new) |
| AC4 | `PacketFinalClassificationFirstCar2021ExpectedValues`, `PacketFinalClassificationLastCar2021ExpectedValues` | `F1Server.Tests/F1-2021/PacketFinalClassification2021Tests.cs` |
| AC5 | `PacketEvent2020SyntheticPenaltyExpectedValues` | `F1Server.Tests/F1-2020/PacketEvent2020Tests.cs` |
| AC6 | `PacketEventSynthetic{Code}2026ExpectedValues`, `{Code}` the event's name (`FastestLap`, `Retirement`, …) | `F1Server.Tests/F1-2026/PacketEvent2026Tests.cs` |
| AC7 | `PacketEventSpeedTrapSessionFastest2022ExpectedValues` | `F1Server.Tests/F1-2022/PacketEvent2022Tests.cs` |
| AC8 | `PacketLapDataSyntheticFirstCar2022ExpectedValues`, `PacketLapDataSyntheticLastCar2022ExpectedValues`, `PacketLapDataSyntheticTimeTrialIndexes2022ExpectedValues` | `F1Server.Tests/F1-2022/PacketLapData2022Tests.cs` |
| AC9 | `PacketCarStatusSyntheticFirstCar2019ExpectedValues`, `PacketCarStatusSyntheticLastCar2019ExpectedValues` | `F1Server.Tests/F1-2019/PacketCarStatus2019Tests.cs` (new) |
| AC10 | `PacketSessionSyntheticFields2026ExpectedValues` | `F1Server.Tests/F1-2026/PacketSession2026Tests.cs` |
| AC11 | manual: the Tester, after step 6, in a scratch worktree outside the repository whose mutated converter is never committed; its result names each site tried and the failing test, for the PR's *Test Plan* | — |

## Approach

Synthetic packets (AC1-3, 5, 6, 8, 9) are written with the shared helper below in spec field order, header first.
Rules for the values, which the Tester applies to every field:

- every field a distinct non-zero value, and different from the value a read shifted by one byte would give;
- floats exactly representable (multiples of 0.25), so asserts are exact; AC3's best lap e.g. `85.5f` → `85500`;
- a field passed through an enum cast or a mapper (`ResultStatusMapper`, `TyreCompoundMapper`, the +1 enum offsets,
  the 2020/2021 infringement insertion) gets a valid spec value whose decoded result differs from its neighbors';
- `bool` fields (fact 11): byte 0 in the first car and 1 in the last, neighbors non-zero; asserted with
  `Assert.IsFalse`/`IsTrue`, never `AreEqual(true, …)`; single-record packets use 0;
- cars between first and last stay zero.

Recorded samples (AC4, AC7): expected values are decoded from the raw bytes by the spec's offsets (a scratch script),
never copied from the converter's output. AC10 copies `F1-2026-Session.packet` and overwrites the 2026 block from
payload offset `F12025SessionSize` with distinct values, as the class's existing synthetic fixture does.

The converters are reached through `PacketAnalyzer` (`GetLapData`, `GetCarStatus`, `GetFinalClassificationData`,
`GetEventData`, `GetSessionData`). No new `.packet` file and no `.csproj` change (`docs/UNIT_TESTS.md`, *Testing
packet converters*). A test asserting the specified value that fails on today's code is a real parsing bug: the
Tester stops and reports it; the Lead decides (mode `decide`).

Early draft PR: no

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Tests` | `Data/SyntheticPacketWriter.cs` | new shared helper |
| `F1Server.Tests` | the test files of *Tests per criterion* | new or extended |

## Signatures (for the Dev's skeleton)

No production API. Tier `tests` has no skeleton; the Tester writes this shared helper in step 6, used by the seven
files with synthetic packets instead of one copy per file (`internal sealed class SyntheticPacketWriter` in
`F1Server.Tests.Data`, little-endian through `BinaryPrimitives`):

- `public SyntheticPacketWriter(int gameVersion, int headerSize, int payloadSize)` — zeroed packet, game version in bytes 0-1, position at payload start
- `public SyntheticPacketWriter(byte[] packetContent, int headerSize)` — copy of a recorded packet, position at payload start
- `public byte[] Content { get; }`
- `public PacketHeader CreatePacketHeader()` — parses `Content` through `ReceivedPacketData`, asserts a header
- `public void MoveTo(int payloadOffset)`
- `public void WriteByte(byte value)`, `public void WriteUInt16(ushort value)`, `public void WriteUInt32(uint value)`, `public void WriteFloat(float value)`, `public void WriteDouble(double value)`, `public void WriteAscii(string value)`

## Test files

The files of *Tests per criterion* and `F1Server.Tests/Data/SyntheticPacketWriter.cs`. Existing test code calling a
changed signature: none. Existing tests stay unchanged; `PacketSession2026Tests`' own fixture may be reused for AC10.
Files no unit test can cover: none.

## Areas

none (no change in behavior)

## Documentation updates

- `docs/UNIT_TESTS.md`, *Testing packet converters* (Tester): a paragraph on value assertions — `SyntheticPacketWriter`, the value rules of *Approach*, first and last car.

## Architecture check

No guarantee of `docs/ARCHITECTURE.md` or `.squad/project.md` touched; production code unchanged.

## Security considerations

- [x] no limits
- [x] none

## Decision records

- none: a test helper and test values, no decision beyond the obvious

## Out of scope / follow-ups

- SessionData 2025 (fact 7): no field was added; its reads are `ExtractSessionData2024`'s, asserted by the 2024 tests.
- Follow-up issue for the orchestrator to create — title: "Decode the collision severity of the F1 2026 event packet";
  body: "The F1 2026 spec (`docs/F1 2026 Telemetry.md`, `EventDataDetails.Collision`) adds `uint8 severity` (0 low,
  1 medium, 2 high) after `vehicle2Idx`. `PacketToEventData.ExtractEventDataSince2024` reads only the two vehicle
  indexes and `EventDataDetails2026` has no property for it. Add the property, decode it for 2026 and assert it.
  Found while planning #694."
- Follow-up issue (fact 12) for the orchestrator to create before the Tester's fix round, its number passed to the
  Tester — title and body in the Lead's `decide` result of step 6.

## Amendments

| Criterion | Change | Reason | Step | Decided by |
| --------- | ------ | ------ | ---- | ---------- |
| AC3 | `ResultStatus` asserted with raw values 0-3 only; the last car's raw 6 → `Retired` moves to the follow-up issue | fact 12 is a production bug; issue #694 forbids production changes, asks for a separate issue and a green suite | 6 | Lead |
