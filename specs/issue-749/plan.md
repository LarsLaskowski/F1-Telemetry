# Plan: Resolve session id 0 in `--test` mode

Source: Issue #749
Tier: standard — the session a recorded packet is evaluated in changes; no security control is created, changed or removed.
Security areas touched: Parsing of external input (`F1Server.Service/TelemetryClient.cs`; the byte parsing itself is unchanged)

## Problem / root cause

A packet with session id `0` belongs to the session of the previous supported packet that had an id. That rule is
applied only in `TelemetryClient.EnqueueReceivedPacket` (`F1Server.Service/TelemetryClient.cs:383-400`), which the UDP
and the replay path call. `ReceiveDataFromFile` (`:271-294`) hands the packet straight to
`PacketProcessor.ProcessPacket`, which sees id `0` as a session change: the recorded session is marked inactive, and the
next packet with the real id starts it again.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `ReceiveDataFromFile` bypasses the resolution (issue) | `TelemetryClient.cs:281-285`: `SetRawData`, then `ProcessPacket` | confirmed |
| 2 | Id `0` is then evaluated as session 0 (issue) | `PacketProcessor.ProcessPacket` compares the header id with `_currentSessionIdentifier`, sets `_isNewSession`, clears `IsActiveSession` and raises `PacketReceived` | confirmed |
| 3 | Live packets inherit the previous id (issue) | `TelemetryClient.cs:387-400`; test `TelemetryClientEnqueueReceivedPacketWithoutSessionIdInheritsLastSessionId` | confirmed |
| 4 | Files with id `0` in their bytes occur in the raw packet log | `LogPacket` names folder and file by the resolved id but writes `PacketRawData`, which `InheritSessionId` leaves unchanged | confirmed |
| 5 | File order restores the predecessor | such a file is named `packet-<inherited id>-<number>`; `Program.AnalyzeFiles` sorts by name, so it follows its session's earlier packets | confirmed |
| 6 | The area document already promises the behavior | `docs/areas/telemetry-ingestion.md`, *Reading packet files*: "evaluated as described above, except that they are not logged" | confirmed |
| 7 | `PacketReceived` is raised synchronously, so a test can observe the evaluated session id | `PacketProcessor.RaisePacketReceived` | confirmed |

## Acceptance criteria

- AC1: A packet with session id `0` passed to `ReceiveDataFromFile` is evaluated in the session of the previous
  supported packet with an id other than `0`: it raises no `PacketReceived` for session `0`, and the next packet with
  that session's id raises none either. After a change to another session, it takes the new session's id.
- AC2: A packet of an unsupported game version read before it does not become its session.
- AC3: With no such packet before it, the packet keeps session id `0`.
- AC4: `ReceiveDataFromFile` logs the warning `PacketWithoutSessionId` once per packet with id `0`, as for live
  packets, and none for a packet with an id.
- AC5: Resolution, warning, queue order and logging of live and replayed packets are unchanged.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `TelemetryClientReceiveDataFromFileWithoutSessionIdInheritsLastSessionId` (ids 111, 0, 111, 222, 0; `PacketReceived` reports exactly 111, 222) | `F1Server.Tests/TelemetryClientTests.cs` |
| AC2 | `TelemetryClientReceiveDataFromFileUnsupportedGameVersionIsNotInherited` (2025/111, 2027/333, 2025/0; reports exactly 111) | `F1Server.Tests/TelemetryClientTests.cs` |
| AC3 | `TelemetryClientReceiveDataFromFileWithoutPredecessorKeepsSessionIdZero` (0; reports exactly 0) | `F1Server.Tests/TelemetryClientTests.cs` |
| AC4 | `TelemetryClientReceiveDataFromFileWithoutSessionIdLogsWarning` (111, 0; one event) | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC5 | existing: `TelemetryClientEnqueueReceivedPacketWithoutSessionIdInheritsLastSessionId`, `TelemetryClientPacketLoggingPacketWithoutSessionIdWritesIntoLastSession`, `TelemetryClientSessionSummaryWithLoggingBacklogFollowsAllPacketLines` | `F1Server.Tests/TelemetryClientLoggingTests.cs` |

AC3 and AC5 pin behavior that holds today, so their tests pass before the fix; AC1, AC2 and AC4 must fail first.

## Approach

- Move the block `TelemetryClient.cs:381` and `:385-400` unchanged in meaning into one private method
  `ResolveSessionId`, which takes the packet, resolves the id and returns whether the packet came without one.
  Its documentation says that the caller holds `_enqueueLock`.
- `EnqueueReceivedPacket` calls it as the first statement inside its lock; the two queue writes stay in the same lock
  and order, and the warning stays after the lock.
- `ReceiveDataFromFile` calls it under `_enqueueLock` between `SetRawData` and `ProcessPacket`, and logs the same
  warning after the lock. It enqueues nothing and does not log the packet.
- The last session id carries over from one subfolder of the test folder to the next, as in a live stream: no reset.
- Method length (`RH2008`): `ReceiveDataFromFile` grows from 24 to about 34 lines, well below `StartReceiving` (59
  lines) in the same file, which has no suppression; `EnqueueReceivedPacket` shrinks.
- The German comment in `ReceiveDataFromFile` is translated on the way (repository language is English).

Early draft PR: no

## Options considered

One option: share the existing rule with the file path. The resolution has to stay in the client, because the raw
packet log needs the resolved id before the packet is processed.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `TelemetryClient.cs` | extract the resolution, use it for file packets |
| `F1Server.Tests` | `TelemetryClientTests.cs`, `TelemetryClientLoggingTests.cs` | new tests |

## Signatures (for the Dev's skeleton)

None: the only new member is private (*Approach*), and no existing signature changes.

## Test files

`F1Server.Tests/TelemetryClientTests.cs` (packets from its `CreateHeaderPacket`) and
`F1Server.Tests/TelemetryClientLoggingTests.cs` (its `CreatePacket` and `RecordingLogger`). No new test double.

Existing test code that calls a changed signature: none. Files no unit test can cover: none.

## Areas

`docs/areas/telemetry-ingestion.md (+30 words)`, now 2221 words: *Reading packet files* names the resolution across
files and folders.

## Documentation updates

- `docs/areas/telemetry-ingestion.md`, *Reading packet files* (Dev): the last bullet adds that a packet with session id
  `0` takes the session of the files read before it, also from a previous subfolder. *Session change detection* already
  states the rule for received packets and stays.
- `docs/ARCHITECTURE.md`, `README.md`, `docs/areas/desktop-tools.md`: none; they do not describe the resolution.

## Architecture check

No guarantee of `.squad/project.md` is touched. The packet pipeline, the parser paths per game year and the order of
logging before processing stay as they are.

## Security considerations

- [x] Byte or length limits on parsed input: no limits added or changed; the id is read by the existing header parser,
  and a packet without a header is passed on unresolved, as live.
- [x] Exceptions that can reach a user-visible message: none added.

## Decision records

- none: no decision beyond the obvious fix

## Out of scope / follow-ups

None.
