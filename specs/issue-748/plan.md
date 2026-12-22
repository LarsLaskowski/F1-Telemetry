# Plan: Write the session summary from the logging worker

Source: Issue #748
Tier: standard — the order and the writing thread of the session summary change; no security control is created, changed or removed.
Security areas touched: File writes (raw packet logs under `/var/f1-telemetry`: which worker writes the summary, not where or what)

## Problem / root cause

`TelemetryClient` has two independent consumers: the processing worker (`ProcessPacketQueue`) and the logging worker
(`ProcessPacketLoggingQueue`). The processing worker detects the session change
(`F1Server.Service/TelemetryClient.cs:844` → `TelemetryStatistics.CheckChangeSession` → `OnStatisticsSessionChanged`)
and starts the summary in a task of its own (line 784). Nothing ties that task to the logging queue, so with a logging
backlog the summary and `Session finished` are appended before the remaining packet lines.

Related defect in the same line, fixed with it: the task gets the live `TelemetryStatistics.LastSessionMetrics`
object, which the next session change overwrites. A summary written late shows the numbers of a later session, and
writing behind the backlog would make that more likely.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The summary is written outside the logging worker | `TelemetryClient.cs:780-786` (`Task.Run`), 1188-1244 | confirmed |
| 2 | When the session change is detected, every earlier received packet is already in the logging queue | `EnqueueReceivedPacket` (`TelemetryClient.cs:379-413`) writes to the logging channel before the packet channel, under `_enqueueLock`; the change is detected only after reading the new session's packet from the packet channel | confirmed |
| 3 | The logging channel is first in, first out with one reader; several writers are allowed | constructor: `Channel.CreateUnbounded` with `SingleReader = true`, `SingleWriter` not set; one worker through `_loggingWorkerStarted` | confirmed |
| 4 | The event passes the live metrics object, overwritten at the next change | `F1Server.Data/TelemetryStatistics.cs:98,150,157`; `PacketsPerSessionMetrics.CopyFrom` makes independent copies of every counter | confirmed |
| 5 | The handler runs synchronously on the thread that detected the change, before the next change can happen | `SessionChanged?.Invoke` in `CheckChangeSession`; only caller in production is `ProcessSinglePacket` | confirmed |
| 6 | In production the protocol name is set exactly when packet logging is on | `F1Server/Program.cs:152-154` | confirmed |
| 7 | Two existing tests set only the protocol name, not `UsePacketLogging`, and expect a summary or its error | `TelemetryClientLoggingTests.cs:756`, `:873` | confirmed |
| 8 | Both files to edit carry no diagnostic today | *Analyzer gate* in a scratch worktree with one comment word changed in each: 0 in changed files | confirmed |

## Acceptance criteria

- AC1: In the protocol of a session, the summary and its `Session finished` line come after the lines of all packets of
  that session received before the first packet of the next session, also when the logging worker is behind.
- AC2: A summary shows the metrics of the session it belongs to, also when further sessions start before it is written.
- AC3: A summary that cannot be written is logged as an error and does not stop packet logging: packets logged after it
  still get their files. A summary does not count as a logged packet (`TotalPacketsLogged`).

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `TelemetryClientSessionSummaryWithLoggingBacklogFollowsAllPacketLines` | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC2 | `TelemetryClientSessionSummaryQuickSessionChangesKeepsOwnMetrics` | `F1Server.Tests/TelemetryClientLoggingTests.cs` |
| AC3 | `TelemetryClientSessionSummaryNotWritableKeepsLoggingPackets` | `F1Server.Tests/TelemetryClientLoggingTests.cs` |

All three follow the existing tests: no `StartReceiving` and no port; packets through `EnqueueReplayPacket`, session
changes through `applicationData.Statistics.CheckChangeSession` on the test thread, `WaitForAsync` for the result.

- AC1: enqueue 200 packets of one session, then change the session twice (first to that session, then to the next) without waiting.
  Wait for `Session finished`; assert 200 packet lines, and that the separator, summary and finished lines all follow
  the last one. Red today: the backlog takes far longer than the start of the task.
- AC2: enqueue the same backlog for session A; record 3 packets in `CurrentSessionMetrics` during A and 1 during B, and
  change A → B → C without waiting. A's summary shows 3 in total, B's shows 1. Red today only by a race: if it passes on
  the unfixed code, the Tester reports it as deferred to step 6.
- AC3: a directory at the path of A's protocol file makes the summary fail; then a packet of B gets its file, the
  error `ErrorWritingPacketToFile` is logged, and `TotalPacketsLogged` equals the number of enqueued packets. It pins
  behavior that holds today, so it is deferred to step 6 (coverage pass).

## Approach

Send the summary through the logging queue, so its position there gives the order (facts 2 and 3).

1. `_logPacketChannel` carries either a packet or a finished session: element type
   `(ReceivedPacketData? Packet, SessionChangedEventArgs? FinishedSession)`, exactly one of them set.
2. One private helper writes an entry to the channel and starts the logging worker if it is not running (the
   `Interlocked` start now in `EnqueueLoggingPacket`). `EnqueueLoggingPacket` and `OnStatisticsSessionChanged` both use
   it; `PacketsLogged` stays counted for packets only.
3. `OnStatisticsSessionChanged` enqueues only when `LastSessionId > 0` and `PacketLoggingProtocolName` is not empty. It
   does not check `UsePacketLogging` (facts 6 and 7). It copies the metrics into a new `PacketsPerSessionMetrics` with
   `CopyFrom` before enqueuing, in a new `SessionChangedEventArgs`. The `Task.Run` goes.
4. `ProcessCurrentLoggingPackets` calls `WriteLastSessionStatistics` for a finished session, without touching
   `TotalPacketsLogged`, `TotalPacketLogTime` or `PacketLoggingTime`. The handling of a packet moves unchanged into a
   private method of its own, so the loop stays short.
5. `EnqueueReceivedPacket` gets a comment that the logging queue must be written before the packet queue, since the
   summary's place depends on it.

`WriteLastSessionStatistics`, `WriteSessionSummary` and the layout of the summary stay as they are.

Sessions that alternate: each change still writes a summary, and packets of the session received after the change may
be logged before or after it, as today.

Shutdown: entries still queued are dropped, now including a waiting summary (today it is written in its own task if the
process lives long enough). This matches the documented rule for queued packets and is documented.

Early draft PR: no

## Options considered

1. **Summary as an entry of the logging queue** (chosen): order follows from the queue, and one worker writes all
   protocol lines.
2. **Logging worker writes the summary when it sees the session change itself:** it may be ahead of the processing
   worker, so the metrics of the session would not be complete.
3. **Wait until the logging queue has drained, then write from the current task** (the issue's second suggestion): needs
   polling or a signal, and under continuous traffic the queue need not become empty.
4. **A second queue for summaries, read when the packet queue is empty:** same drain problem, plus a second wake-up.
5. **A dedicated entry type instead of the tuple:** one more file for a private field with two cases; no gain.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `TelemetryClient.cs` | as in *Approach*, private members only |
| `F1Server.Tests` | `TelemetryClientLoggingTests.cs` | three tests |

## Signatures (for the Dev's skeleton)

None: only private members change, so there is no skeleton.

## Test files

`F1Server.Tests/TelemetryClientLoggingTests.cs`. Existing tests stay unchanged, including
`TelemetryClientSessionSummaryIsWrittenIntoProtocol` and `TelemetryClientSessionSummaryNotWritableLogsError`; no call
site changes. Files no unit test can cover: none.

## Areas

`docs/areas/telemetry-ingestion.md` (+45 words), 2189 words now.

## Documentation updates

Dev, in `docs/areas/telemetry-ingestion.md`:

- *Raw packet logging*, the bullet "When the session id changes, …": the summary follows the lines of all packets of
  that session received before the change, and its numbers are those of that session.
- *Limits and errors*, "Packets still queued when the service shuts down are discarded": also a session summary still
  waiting behind queued packets.

`docs/ARCHITECTURE.md` and `README.md` only link the area or name the setting: no change. The metrics in
`docs/areas/observability.md` and the counters in `docs/areas/championships-statistics.md` count packets only and stay
true. The repository has no changelog file.

## Architecture check

No guarantee of `.squad/project.md` is touched. Logging still runs beside processing: the handler only copies counters
and writes to an unbounded channel, no file access on the processing worker.

## Security considerations

- [x] Limits on parsed input: no limits added or changed. The path still comes from the numeric game version and
  session id only.
- [x] Exceptions reaching a user-visible message: none. I/O and access errors go to the log as today; any other
  exception is caught by the logging worker's loop, which continues.
- [x] Queue growth: at most one more entry per session change, holding one copy of the counters. The queue is unbounded
  already and holds every packet; today each change starts a task instead. Without a protocol name nothing is queued.

## Decision records

none: no decision beyond the obvious fix; the behavior goes into the area document.

## Out of scope / follow-ups

None.

## Challenge notes

The plan holds up. The root cause, the approach (summary as an entry of the logging queue), the scope and the tier are right. I have three minor test notes and no major objection.

**Checked in the code**
- **Facts 2, 3 and 5:** confirmed at `F1Server.Service/TelemetryClient.cs:379-413`, `:94-100`, `:844` and `:1027-1037`. The logging queue is written before the packet queue, under one lock. There is one reader. `CheckChangeSession` has no other production caller.
- **Facts 4 and 6:** confirmed at `F1Server.Data/TelemetryStatistics.cs:150-157` and `F1Server/Program.cs:152-154`.
- **Writers:** after the change, the logging worker is the only writer of the protocol files. `WriteNewSessionStarts` and `WriteLogProtocol` already run on it.

**Checked by running the unfixed code**

I put a probe test in a scratch copy, not in the repository. It enqueued 200 packets of session A, then made 30 session changes without waiting, and ran 5 times.
- **AC1 is red in 5 of 5 runs.** The `Session finished` line was at line index 21 to 24 of the protocol, before nearly all of the 200 packet lines.
- **The metrics defect is red in 5 of 5 runs.** All 30 summaries showed the total of the last session.
- **One run logged only 199 of 200 packet lines.** I did not trace the cause. It is probably a collision between the two writers, because `OpenProtocolWriter` opens the file with `FileShare.Read`, so a second concurrent writer fails and its line is dropped. The planned single writer would remove that.

**Minor objections**

1. **minor, AC2 test (Tester):** Change through a longer chain of sessions (for example 30), each with a different number of recorded packets, instead of only A → B → C. Assert that each summary shows its own session's total. Keep the backlog of session A in front. The plan calls this test "red today only by a race" and allows deferring it to step 6. With the longer chain it was red in every probe run, so it can be written as a failing test in step 5. I did not probe the three-session version.

2. **minor, AC3 test (Tester):** Do not enqueue any packet of session A, whose protocol path is blocked by the directory; or else assert something that only the failed summary can cause. The plan does not say whether A has packets. A packet of A would also fail at its session start line and log the same `ErrorWritingPacketToFile` event (`TelemetryClient.cs:940-955`, through `WriteSessionStartIfChanged`). The error assertion would then pass even if no summary was ever attempted.

3. **minor, AC1 test (Tester):** Keep the assertion that every enqueued packet has its line, next to the order assertion. It also guards against the lost packet line seen in the probe, which the plan's problem section does not mention. An order-only assertion would miss it.
