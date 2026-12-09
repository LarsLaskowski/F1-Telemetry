# Plan: Packet ingestion logs and registers packets inconsistently

Source: Issue #726
Tier: standard — six behavior fixes in the receive, logging and processing path; no security control is created, changed or removed (the version check is input handling, the logging root stays a constant).
Security areas touched: Parsing of external input (`F1Server.Service/TelemetryClient.cs` receive path, header version check in `PacketProcessor`); File writes (raw packet logs under `/var/f1-telemetry`, `F1Server/Program.cs`, `TelemetryClient.cs`); Logging of external data (`PacketWithoutSessionId` moved to `TelemetryClient.EnqueueReceivedPacket`, `ErrorWritingPacketToFile` added to `WriteLastSessionStatistics`)
## Problem / root cause

1. **Logging outside the container** — `Program.StartApplication` (`F1Server/Program.cs:390-395`) sets `UsePacketLogging` from the setting and a placeholder `PacketLoggingPath`, no protocol name. In the container (`:366-387`) `Activating telemetry logging` is printed and `_useLogging` set before the directory check, so a missing `/var/f1-telemetry` logs nothing while claiming otherwise (related defect).
2. **Unknown versions registered** — `PacketProcessor.ProcessPacket` (`F1Server.Service/Runtime/PacketProcessor.cs:179-186`) calls `CheckGameVersion` for any `GameVersion`; `CheckGameVersion` (`:635-696`) adds `F1 <version>`. The same packet also runs the session change at `:168-177` (related defect, fact 4).
3. **Session starts line** — `TelemetryClient.OnStatisticsSessionChanged` (`F1Server.Service/TelemetryClient.cs:725-735`) writes it only when `LastSessionId == 0`, from the processing thread in a `Task.Run`, into a file whose directory the logging worker may not have created yet (`WriteNewSessionStarts`, `:1105-1118`, `FileMode.Append`).
4. **Car Telemetry 2 folder** — no case in `ReplaceFilePathTokens` (`TelemetryClient.cs:531-550`), so `_ => "not-specified"`.
5. **Session id 0 race** — one `PacketHeader` instance goes into both channels (`EnqueueLoggingPacket`, `:957-976`, and `_packetChannel`); the processing worker overwrites `UniqueSessionId` (`:789-798`) while the logging worker skips id 0 (`:873`).
6. **Time Trial processing unreachable** — `PacketToSessionData.IsSessionRecordable` (`F1Server.Core/Packets/PacketToObject/PacketToSessionData.cs:420`) makes time trials unrecordable; `ProcessPacketInternal` (`PacketProcessor.cs:475`) calls a processor only with a `Session`, created only for recordable sessions (`CheckNewSession`, `:741-747`).

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Outside the container the placeholder path is used, no protocol name is set | `Program.cs:390-395` | confirmed |
| 2 | In the container `Activating telemetry logging` is printed and `_useLogging` set even when `/var/f1-telemetry` is missing; with an empty path `EnqueueLoggingPacket` then logs nothing | `Program.cs:370-382`, `TelemetryClient.cs:960` | confirmed |
| 3 | Any header version is registered as `F1 <version>` | `PacketProcessor.cs:179-183`, `:657-666` | confirmed |
| 4 | A stray packet with another session id marks the session new and inactive; a packet type the analyzer returns as `UnknownData` for any version (Car Damage, Lobby Info, …) then sets `Session = null` | `PacketProcessor.cs:168-177`, `PacketAnalyzer.cs:160-168`, `PacketProcessor.cs:565-573` | confirmed |
| 5 | `PacketHeader.HeaderSize` is non-zero exactly for 2019–2026 | `F1Server.Core/Packets/Data/PacketHeader.cs:26-37` | confirmed |
| 6 | "Session starts" is written only for the first session after start | `TelemetryClient.cs:727-734`; `TelemetryStatistics.CheckChangeSession` sets `LastSessionId` to the previous id, `0` only the first time | confirmed |
| 7 | The protocol write fails when the session directory does not exist yet; the exception stays in an unobserved `Task.Run` | `TelemetryClient.cs:733`, `:1111` | confirmed |
| 8 | Car Telemetry 2 lands in `not-specified`, pinned by a test | `TelemetryClient.cs:549`; `TelemetryClientLoggingTests.cs:313` | confirmed |
| 9 | Logging and processing share the header object; logging reads the id the processing worker may overwrite | `TelemetryClient.cs:614-619`, `:312-319`, `:793`, `:873` | confirmed |
| 10 | UDP callback and replay task are two producers on different threads | `ReceiveCallback` (`:567`), `ReceiveReplayPackets` task (`:238`) | confirmed |
| 11 | `TimeTrialProcessor` stores nothing; it only adds team names to a span | `F1Server.Service/Processors/TimeTrialProcessor.cs:46-86` | confirmed |
| 12 | Time trials are never recorded, so the processor is never reached | `PacketToSessionData.cs:420`, `PacketProcessor.cs:475`, `:741-747`, `:565-573` | confirmed |
| 13 | The game sends the Time Trial packet only in time trial mode | `docs/F1 2024 Telemetry.md:907` | confirmed |
| 14 | `--test` mode resolves no id-0 packet (`ReceiveDataFromFile` bypasses `ProcessSinglePacket`) | `TelemetryClient.cs:267-290` | confirmed |

## Acceptance criteria

- AC1: `Program.ConfigurePacketLogging` switches logging on only when `runInDocker` is true, the setting is exactly `true` and the root directory exists; then it sets `UsePacketLogging`, `PacketLoggingPath` = `<root>/#Version/#Session/#PacketType`, `PacketLoggingProtocolName` = `<root>/#Version/#Session/received-packets.log`, prints `Activating telemetry logging` and `Set logging path to <path>`, and returns `true`. Otherwise `UsePacketLogging` stays `false`, both paths stay empty, it returns `false` and prints exactly one line: outside the container with setting `true` `Telemetry logging is only available in the container!`; outside with any other value nothing; in the container with another value `Logging is not enabled!`; in the container with `true` but no directory `Telemetry logging not activated: <root> does not exist!`.
- AC2: A packet whose `PacketHeader.IsSupportedGameVersion` is false (versions 2018, 2027, 0): `PacketProcessor.ProcessPacket` returns `false` with an empty `LastError`, registers no game version, leaves `CurrentGame` and the session state unchanged (a recorded session keeps its `Session` and stays active across such a packet with another session id), and `TelemetryClient` passes it to no `TelemetryStatistics.CheckChangeSession` call.
- AC3: With logging on, the logging worker writes one `Timestamp: … UTC # Session starts` line into a session's protocol file each time the (game version, session id) of the logged supported packets changes, before that packet's line — also for the second and later sessions. Every protocol write (packet line, session start, last-session summary) creates the protocol file's directory when it is missing.
- AC4: Car Telemetry 2 packets are logged in the type folder `car-telemetry-2`; packets with an id outside the known types stay in `not-specified`.
- AC5: A packet of a supported version with session id `0` gets the last non-zero session id of a supported packet received before it, set in `TelemetryClient.EnqueueReceivedPacket` before it enters either channel (its `IsSessionIdInherited` is then `true`); so it is logged into that session's folder regardless of worker timing. Without such a predecessor it keeps `0` and is not logged. `PacketWithoutSessionId` is still logged for every id-0 packet and its `ProcessCurrentPacket` span still marked as error.
- AC6: `ProcessorFactory.GetProcessor` returns `null` for a Time Trial packet; `TimeTrialProcessor` no longer exists. The Time Trial packet is still read by `PacketAnalyzer`.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ProgramConfigurePacketLoggingInContainerWithDirectorySetsLoggingPaths`; `ProgramConfigurePacketLoggingOutsideContainerWithSettingRefusesLogging`; `ProgramConfigurePacketLoggingSettingNotTrueKeepsLoggingOff` (DataRow container true/false); `ProgramConfigurePacketLoggingInContainerWithoutDirectoryKeepsLoggingOff` | `F1Server.Tests/ServerProgramPacketLoggingTests.cs` |
| AC2 | `PacketHeaderIsSupportedGameVersionMatchesHeaderSizes` (DataRows 0, 2018, 2019, 2026, 2027) | `F1Server.Tests/PacketHeaderTests.cs` |
| AC2 | `PacketProcessorProcessPacketUnsupportedGameVersionRegistersNoGame` (DataRows 2018, 2027); `PacketProcessorProcessPacketUnsupportedGameVersionKeepsRecordedSession` (Car Damage header of 2027, other session id, between two packets of a started 2025 session) | `F1Server.Tests/Runtime/PacketProcessorGameVersionTests.cs` |
| AC2 | `TelemetryClientEnqueueReplayPacketUnsupportedGameVersionKeepsStatisticsSession` | `F1Server.Tests/TelemetryClientTests.cs` |
| AC3 | `TelemetryClientPacketLoggingEverySessionWritesOneSessionStartLine` (sessions A, B: each protocol file holds exactly one start line, before every `# Number:` line); `TelemetryClientPacketLoggingProtocolInMissingDirectoryWritesLines` (protocol name in a folder the packet path never creates) | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC4 | `TelemetryClientPacketLoggingPacketTypeTokenWritesPacketIntoTypeDirectory` (adapted: row `car-telemetry-2`, plus an unknown id row → `not-specified`) | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC5 | `TelemetryClientEnqueueReceivedPacketWithoutSessionIdInheritsLastSessionId` (asserted synchronously after the call); `TelemetryClientPacketLoggingPacketWithoutSessionIdWritesIntoLastSession` | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC5 | `ReceivedPacketDataInheritSessionIdSetsSessionIdAndFlag`; `ReceivedPacketDataSetRawDataResetsInheritedSessionId` | `F1Server.Tests/ReceivedPacketDataTests.cs` |
| AC6 | `ProcessorFactoryGetProcessorTimeTrialPacketReturnsNull` | `F1Server.Tests/Processors/ProcessorFactoryTests.cs` |

## Approach

**AC1.** New `Program.ConfigurePacketLogging` holds the whole decision; `StartApplication` keeps `Runs in docker...` / `Runs on local machine...`, calls it with `Environment.GetEnvironmentVariable("F1SERVER_RUN_TELEMETRY_LOGGING")` and a private constant `PacketLoggingRoot = "/var/f1-telemetry"`, and sets `_useLogging` from its result. Console lines exactly as AC1, one per line, in that order. Paths are built with `/` as today (the image is Linux).

**AC2.** `PacketHeader.IsSupportedGameVersion => HeaderSize > 0` is the one shared check (four callers: `PacketProcessor`, the statistics call, the id resolution and the session-start tracking in `TelemetryClient`). In `PacketProcessor.ProcessPacket`, a header that is not supported returns before the session and game checks: `isProcessed` stays `false`, `LastError` empty (the existing "ignored, not an error" outcome). In `TelemetryClient.ProcessSinglePacket`, `CheckChangeSession` runs only for a supported header. Such packets are still logged raw.

**AC3.** Session starts move into the logging worker: two fields `_lastLoggedGameVersion` / `_lastLoggedSessionId`, read and written only by that worker; a private `WriteSessionStartIfChanged(PacketHeader packetHeader)` runs after `CheckAndCreateLoggingPath` and before `WriteLogProtocol` for a supported header, calls `WriteNewSessionStarts` on a change and updates the fields. `OnStatisticsSessionChanged` keeps only the summary branch (`LastSessionId > 0`). One private static `StreamWriter OpenProtocolWriter(string protocolFile)` creates the directory (`Path.GetDirectoryName`) and opens the append stream; `WriteLogProtocol`, `WriteNewSessionStarts` and `WriteLastSessionStatistics` all use it. `WriteLastSessionStatistics` catches `IOException` and `UnauthorizedAccessException` and logs `ErrorWritingPacketToFile`, so its `Task.Run` cannot end in an unobserved exception. The summary stays on the processing side (Out of scope).

**AC4.** `PacketTypes.CarTelemetry2 => "car-telemetry-2"` in `ReplaceFilePathTokens`.

**AC5.** New `internal void EnqueueReceivedPacket(ReceivedPacketData packetData)`, used by `ReceiveCallback` and `EnqueueReplayPacket` instead of their `EnqueueLoggingPacket` + `_packetChannel.Writer.TryWrite` pairs. Under a new `Lock _enqueueLock` it resolves the id (supported header: id `0` → `PacketWithoutSessionId` logged, and `InheritSessionId(_lastReceivedSessionId)` when that is non-zero; id non-zero → `_lastReceivedSessionId` updated), then writes to the logging channel and the processing channel, so both see one order even with two producers. The lock holds no I/O; counters and metrics stay outside it. `ProcessSinglePacket` loses the fix-up and its `ref ulong lastSessionId` (and `ProcessCurrentPackets` its local); it marks the span `Error` "Packet without session id" when the id is `0` or `IsSessionIdInherited`. `ReceivedPacketData.InheritSessionId` sets the header id and the flag; `SetRawData` resets the flag.

**AC6.** Delete `F1Server.Service/Processors/TimeTrialProcessor.cs` and its case in `ProcessorFactory.GetProcessor`. `PacketToTimeTrialData`, the data classes and the packet metrics stay. `LapDataProcessor`'s time trial lap rule stays (pure, tested; not reached while time trials are unrecorded).

Early draft PR: no

## Options considered

- AC1: refuse outside the container vs. a configurable directory — [0006](../../docs/decisions/0006-raw-packet-logging-only-in-the-container.md).
- AC2: ignore before session tracking vs. only skip the registration vs. reject as error — [0007](../../docs/decisions/0007-packets-of-unsupported-game-versions-are-ignored.md).
- AC6: remove the processor vs. make time trials recordable (both named in the issue) — [0008](../../docs/decisions/0008-time-trial-processor-removed.md).
- AC5: (a) resolve once at enqueue under a lock — chosen, one order for both workers; (b) each worker keeps its own last id without mutating the shared header — no lock, but with two producers the channels can see different orders, so a packet could land in another folder than it is evaluated for; (c) copy the header per channel — an allocation per packet on the hot path and still two fallbacks.
- AC3: (a) start line from the logging worker — chosen, deterministic order before the first packet line; (b) keep it on `SessionChanged` and also write it for later sessions — still races the logging worker and the directory creation.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server | `Program.cs` | `ConfigurePacketLogging`, constant, `StartApplication` |
| F1Server.Core | `Packets/Data/PacketHeader.cs` | `IsSupportedGameVersion` |
| F1Server.Core | `Data/ReceivedPacketData.cs` | `IsSessionIdInherited`, `InheritSessionId`, reset in `SetRawData` |
| F1Server.Service | `TelemetryClient.cs` | AC2–AC5 |
| F1Server.Service | `Runtime/PacketProcessor.cs` | AC2 guard |
| F1Server.Service | `Processors/ProcessorFactory.cs`, `Processors/TimeTrialProcessor.cs` | case removed, file deleted |

## Signatures (for the Dev's skeleton)

- `internal static bool ConfigurePacketLogging(TelemetryClient telemetryClient, bool runInDocker, string? loggingSetting, string loggingRoot)` in `Program`
- `public bool IsSupportedGameVersion => HeaderSize > 0;` in `PacketHeader` (final: the skeleton writes it for real)
- `public bool IsSessionIdInherited { get; private set; }` in `ReceivedPacketData`
- `public void InheritSessionId(ulong sessionId)` in `ReceivedPacketData`
- `internal void EnqueueReceivedPacket(ReceivedPacketData packetData)` in `TelemetryClient`

Deleted: `TimeTrialProcessor` (with its factory case; done in step 6, so AC6's test fails until then). Private members (`OpenProtocolWriter`, `WriteSessionStartIfChanged`, fields) are in *Approach*. No name or parameter list hits the *Writing code* refusals (four parameters at most, no nested type, no keyword names).

## Test files

New: `F1Server.Tests/ServerProgramPacketLoggingTests.cs`, `F1Server.Tests/PacketHeaderTests.cs`, `F1Server.Tests/Runtime/PacketProcessorGameVersionTests.cs`. Extended: `TelemetryClientLoggingTests.cs`, `TelemetryClientTests.cs`, `ReceivedPacketDataTests.cs`, `Processors/ProcessorFactoryTests.cs`. AC1's tests build the client as `TelemetryClientLoggingTests.CreateServiceProvider` does and capture the console as `ServerProgramTests.InvokeWriteStatistics` does, with a temp directory as root.

Existing test code a change affects, all adapted by the Tester:
- `TelemetryClientLoggingTests.TelemetryClientPacketLoggingPacketTypeTokenWritesPacketIntoTypeDirectory` — Car Telemetry 2 row (AC4).
- `Processors/TimeTrialProcessorTests.cs` — deleted.
- `ProcessorFactoryTests.ProcessorFactoryGetProcessorSupportedPacketTypesReturnsMatchingProcessors` — Time Trial row removed.
- `F1-2024/PacketProcessor2024Tests.PacketProcessorTimeTrialProcessorIsTimeTrialProcessor2024` — deleted; `F1-2026/PacketProcessor2026Tests.PacketProcessorGetProcessor2026ReturnsCorrectProcessorPerPacketType` — Time Trial row removed.
- `TelemetryClientPacketLoggingProtocolNameWritesOneLinePerPacket` — its protocol now also holds the start line: its wait loop and assertion count `# Number:` lines.
- Kept unchanged: `TelemetryClientReceiveUdpPacketWithoutSessionIdLogsPacket` (first packet id 0, version 2025: still logs `PacketWithoutSessionId`, still processed).

Files no unit test can cover: none (`StartApplication`'s call is startup glue, but its decision moves into the tested method).

## Areas

- `docs/areas/telemetry-ingestion.md (+170 words)`: *Supported game versions and packets* — packets of another packet format take no part in session change detection and register no game version; Time Trial packets read but not evaluated. *Session change detection* — "previous packet of a supported game version"; id 0 without predecessor. *Raw packet logging* — the four console outcomes of AC1, type folder `car-telemetry-2` and `not-specified` for other ids, a `Session starts` line before the first line of every session change, unsupported versions logged under their version folder without session lines, id-0 packets before any session not logged. *Limits and errors* — a protocol line that cannot be written is logged as an error. *Related decisions* — 0006, 0007, 0008.
- `docs/areas/sessions.md (+5 words)`: game version entry only for a supported game version (2019–2026).
- `docs/areas/championships-statistics.md (+6 words)`: a statistics session changes only on a packet of a supported game version.

## Documentation updates

All by the Dev, after the code is green:
- the three area documents above;
- `docs/ARCHITECTURE.md`: step 2 of the packet pipeline — packets of unsupported versions are ignored before session tracking (link 0007); step 5 — `TimeTrial` removed from the processor list;
- `README.md`: `F1SERVER_RUN_TELEMETRY_LOGGING` row — "Only in the container image".
- `.squad/project.md (+6 words)`: *Integration surface*, *A new game year* — add `PacketHeader.HeaderSize` (decides the supported versions) to the first bullet; the Dev reports the exact text, the orchestrator writes it.

## Architecture check

One parser path per game year holds: no parser changes, the Time Trial parser stays. Supported versions now follow `HeaderSize`, so a new year must be added there (it already must, for header sizes). Observability: `PacketWithoutSessionId`, the error span and the metrics stay; only their call site moves. Multi-database: no schema change.

## Security considerations

- [x] No limits.
- [x] None: console texts are fixed; protocol write errors go to the log only. File paths take only the numeric version and session id from the packet (decimal formatting of `ushort`/`ulong`), under a constant root; outside the container no path is used.

## Decision records

- `docs/decisions/0006-raw-packet-logging-only-in-the-container.md` (Proposed)
- `docs/decisions/0007-packets-of-unsupported-game-versions-are-ignored.md` (Proposed)
- `docs/decisions/0008-time-trial-processor-removed.md` (Proposed)

## Out of scope / follow-ups

Proposed issues for the orchestrator:
- **"Session summary in the packet protocol can precede the last packet lines of its session"** — body: `WriteLastSessionStatistics` runs on the processing side when the statistics see a new session, while the logging worker may still be writing packets of the previous session, so the summary and `Session finished` line can appear before them. Write it from the logging worker or after the logging queue drained.
- **"`--test` mode does not resolve packets with session id 0"** — body: `TelemetryClient.ReceiveDataFromFile` bypasses the id resolution (fact 14), so recorded id-0 packets are evaluated as session 0 instead of the previous session, unlike live packets.

## Challenge notes

Devil's Advocate, plan mode, issue #726 (`/home/user/F1-Telemetry/specs/issue-726/plan.md`)

I checked every claim the plan relies on against the code and none of them is wrong:
- **Logging setup:** `F1Server/Program.cs:362-395` has the placeholder path outside the container. In the container it prints "Activating" and sets `_useLogging` before checking the directory.
- **Session id 0:** the fix-up and the 0-skip in the logging worker are at `F1Server.Service/TelemetryClient.cs:767-776` and `:873`. Both channels get the same header object (`ReceiveCallback` and `EnqueueReplayPacket`).
- **Session starts line:** it is written only when `LastSessionId == 0` (`TelemetryClient.cs:727-734` together with `F1Server.Data/TelemetryStatistics.cs:133-157`). It opens the file with `FileMode.Append` and creates no directory (`:1105-1118`).
- **Car Telemetry 2:** there is no case in `ReplaceFilePathTokens`. An unknown packet id can be produced, because `ReceivedPacketData.ParseHeaderFields` casts `byte + 1` to `PacketTypes`.
- **Supported versions:** `HeaderSize` is non-zero exactly for 2019–2026 (`PacketHeader.cs:26-37`). `CheckGameVersion` adds a row for any version (`PacketProcessor.cs:635-696`).
- **Time trials:** they are never recordable (`PacketToSessionData.cs:420`). `CheckNewSession` creates a `Session` only for a recordable session, and the processor runs only when there is a `Session` (`PacketProcessor.cs:475`, `:741-747`). So `TimeTrialProcessor` cannot be reached at runtime. The only references to it are the factory case and the tests the plan lists.
- **Container directory:** the Dockerfile declares `VOLUME ["/var/f1-telemetry"]` (`Dockerfile:69`), so the directory exists in the container and the plan's AC1 behavior is right for the target host.
- **Desktop tools:** none of them depends on the type-folder names (`F1ReplayClient`, `F1SessionFolderRename`, `F1PacketTester`).

The scope, the tier (standard) and the options chosen hold up. Three minor objections, each written as an instruction for the plan's *Challenge notes*:

1. **minor — which id-0 packets get the warning.** AC5 says `PacketWithoutSessionId` is logged "for every id-0 packet". *Approach* AC5 logs it only inside the "supported header" branch, but `ProcessSinglePacket` marks the span `Error` for any packet with id 0. Instruction for the Dev: log `PacketWithoutSessionId` for every packet whose header has `UniqueSessionId == 0`, whatever its version, so the warning and the error span always go together. Inherit an id only for a supported version, and update `_lastReceivedSessionId` only from one. Why this is minor: the plan contradicts itself, and the Dev can settle it without changing the plan.

2. **minor — packets without a header, and the lock.**
   - Packets shorter than a header have `PacketHeader == null` (`ReceivedPacketData.AnalyzePacketHeader`), and both channels accept them today.
   - Instruction for the Dev: in `EnqueueReceivedPacket`, skip the id resolution for a null header and still enqueue the packet in both channels.
   - Call `Logger.PacketWithoutSessionId` after releasing `_enqueueLock`. The plan says the lock holds no I/O, and a logger sink is I/O.
   - Instruction for the Tester: add one case where a header-less packet goes through `EnqueueReceivedPacket` without an exception and still reaches processing.
   - Why this is minor: an edge case of the chosen design, not a different design.

3. **minor — interleaved sessions in AC3.** With the start-line rule in AC3, a session's file can get more than one start line. A supported packet of another session arriving inside session A (A, B, A) writes a second `Session starts` line into A's protocol. The order is still deterministic, but the area document's wording "before the first line of every session change" could be read as one start line per session. Instruction for the Dev: say in `docs/areas/telemetry-ingestion.md` that a start line is written whenever the logged (version, session id) differs from the previous logged packet's, so interleaved sessions each get one start line per switch back. Instruction for the Tester: the AC3 test keeps sessions A and B strictly one after the other, so "exactly one start line per file" holds for its fixture. Why this is minor: documentation precision; the behavior matches AC3 as written.

## Security notes

I approve the plan. Its tier (`standard`) is right. I have one non-blocking finding: the plan touches the "Logging of external data" security area without listing it.

Mode: plan. Work folder: `/home/user/F1-Telemetry/specs/issue-726`. I read `plan.md`, decision records 0006 to 0008, `.squad/project.md` (*Security areas*), the security row of *Tiers* in `.squad/routing.md`, `SECURITY.md`, and the code the plan cites: `F1Server.Service/TelemetryClient.cs`, `F1Server/Program.cs`, `F1Server.Core/Data/ReceivedPacketData.cs`, `F1Server.Core/Packets/Data/PacketHeader.cs` and `F1Server.Service/Runtime/PacketProcessor.cs`.

### Tier check
`standard` fits. No security control is created, changed or removed:
- **AC2:** the `IsSupportedGameVersion` check keeps packets of unknown versions from being evaluated. That is input handling (the routing table's "a parser's validation"), not a guard on what an attacker may reach.
- **AC1:** the logging root stays the constant `/var/f1-telemetry`. Outside the container the old placeholder path (`Program.cs:394`, a relative directory named `---path to directory---\...` under the working directory) is dropped, so no write path is configurable or added. That shrinks the write surface and does not change a confinement.
- **AC5 and AC6:** the session-id inheritance and the removal of `TimeTrialProcessor` touch no control. AC6 removes code that was never reached.

### Security areas
- **Parsing of external input:** I checked every way a packet reaches the code AC2 guards:
  - UDP goes through `ReceiveCallback`, and replay TCP goes through `EnqueueReplayPacket`. Both end in the new `EnqueueReceivedPacket`.
  - `--test` mode (`ReceiveDataFromFile`, `TelemetryClient.cs:281`) calls `PacketProcessor.ProcessPacket` directly. The guard sits inside `ProcessPacket`, so this path is covered too.
  - The only caller of `CheckGameVersion` is `PacketProcessor.cs:183`, and the only caller of `CheckChangeSession` is `TelemetryClient.cs:800`. Both are behind the guard.
  - The version is a little-endian `ushort` that `ParseHeaderFields` reads directly. There is no case, encoding or alternate form that could slip past `HeaderSize > 0`.
  - A packet whose header fails to parse (`PacketHeader` is `null`) must still be enqueued by `EnqueueReceivedPacket`. The existing test `TelemetryClientTests.cs:354-365`, which replays a 4-byte packet and asserts `PacketsInQueue == 1`, already pins this. A null dereference there would also end the replay accept loop, because `ReceiveReplayPackets` only catches `IOException` and `SocketException`. The Dev should therefore keep the null-conditional check.
- **File writes:**
  - Paths are built only from the constant root plus decimal-formatted `ushort` and `ulong` values (`ReplaceFilePathTokens`, `TelemetryClient.cs:503-515`) and a fixed folder name per packet type (the new `car-telemetry-2` is a literal). No traversal is possible.
  - `OpenProtocolWriter` creates only the parent directory of such a path.
  - The new start-line writes run in the logging worker's existing try/catch (`TelemetryClient.cs:887-905`). `WriteLastSessionStatistics` now catches its own I/O errors, which removes the unobserved-task failure.
  - Anyone on the network can still create one folder per session id and per version, because unsupported versions are still logged raw. That predates this plan, logging is opt-in and container-only, and the plan adds nothing to it. It is not a finding here.
- **Locking in AC5:** `_enqueueLock` adds no blocking I/O to the receive path. The one log call under it (`PacketWithoutSessionId`) went off at the same rate before, once per packet with session id 0, so it gives an attacker no amplification.
- **Measurements:** I ran none. No security claim in the plan rests on measured or library behavior beyond documented BCL semantics (`Directory.CreateDirectory`, decimal formatting of unsigned integers).
- **Resource bounds:** the plan claims none ("No limits"), which matches the change.

### Findings

[NON-BLOCKING] `specs/issue-726/plan.md`, line *Security areas touched*: the change touches "Logging of external data" (`.squad/project.md:40`) without listing it. The `PacketWithoutSessionId` warning moves from `ProcessSinglePacket` (`TelemetryClient.cs:795`) into `EnqueueReceivedPacket`, on the receive thread. It logs the packet type and session id taken from the packet. `WriteLastSessionStatistics` gets a new `ErrorWritingPacketToFile` call that logs an exception whose message contains a path built from packet values. The logged values are bounded (an enum and numbers), so I see no injection risk, but the record should name the area so the Reviewer checks the moved and added log calls with its *Logger arguments* check. Smallest fix: append to the line, verbatim, `; Logging of external data (`PacketWithoutSessionId` moved to `TelemetryClient.EnqueueReceivedPacket`, `ErrorWritingPacketToFile` added to `WriteLastSessionStatistics`)`. Recommendation: fix now
