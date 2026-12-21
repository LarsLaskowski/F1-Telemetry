# Plan: Keep a failed invalid-session removal out of the live view and retry it

Source: Issue #744
Tier: standard — it changes when a session is live, removed and finished, and touches no security control.
Security areas touched: none

## Problem / root cause

`F1Server.Service/Runtime/PacketProcessor.cs`: a Participants packet with team 41 makes `ParticipantsProcessor` set
`IsInvalidSession`. `ProcessPacket` resets that flag *before* calling `RemoveInvalidSessionFromDatabase` (lines
599–605). When the removal fails, `Session` stays set, the live data is cleared (lines 803–807), and the block at line
615 sees `LiveSessionId == 0` with a stored `CurrentSession` and sets id and data again. As the flag is gone, nothing
remembers that a removal is due.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | A failed removal restores id and data in the same call | `PacketProcessor.cs` 599–619, 784–807 | confirmed |
| 2 | The removal is not retried | flag reset in line 602; `IsRecordable` is `false` (`ParticipantsProcessor.cs` 67), so line 549 lets no later packet reach a processor | confirmed |
| 3 | `isLiveSession` is already `false` then, so clients get `false` with a non-zero id | line 806 | confirmed |
| 4 | Related defect: the end of such a session marks it finished, which puts it into the session list | `IsActiveSession` stays `true`, so `SEND` or a Final Classification reaches `FinishSession()` (lines 533–536, 554–557); it needs only `CurrentSession.DbId > 0` | confirmed |
| 5 | Repository deletes report a failure as `false`/`-1`, they do not throw; nothing left to delete is a success, so a retry finishes a partial removal | `RepositoryBase{TQueryable,TEntity}.cs`, `Remove`, `RemoveWhere`, `ExecuteRawSql` | confirmed |
| 6 | Participants packets arrive every 5 seconds in every supported version, Session packets twice per second | `docs/F1 20XX Telemetry.md`, *Frequency* | confirmed |
| 7 | The in-memory test database offers no way to make this removal fail | static context pool with fixed options (`RepositoryFactory.cs`), no foreign keys or raw SQL (`docs/UNIT_TESTS.md`) | confirmed |
| 8 | `PacketProcessor.cs` already carries IDE0007 (line 131, `uint packetTimestamp = 0`); other diagnostics unknown | to verify: *Analyzer gate* output for the file, orchestrator, step 7 (issue #720 names the file for IDE0007; no `dotnet` was on the path while planning) | unverified |

## Acceptance criteria

- AC1: When the removal of an invalid session fails (a repository reports the failure, or an exception is thrown), the
  live session id is `0`, live session data and live positions are `null` and `IsLiveSession` is `false` after that
  packet, and stay so for every further packet of the session.
- AC2: The next Participants packet of the same session tries the removal again; when it succeeds, the session is gone
  from the database, the runtime session is `null` and the session list version has grown by one.
- AC3: Any other packet of that session starts no removal attempt.
- AC4: When another session starts while the removal is still due, it is tried once more before the previous session is
  dropped; the new session is recorded and becomes the live session whether that attempt succeeds or fails.
- AC5: A session whose removal is due is not marked finished by a session end event or a Final Classification packet,
  and its end does not change the session list version.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `PacketProcessorProcessPacketFailedRemovalKeepsLiveSessionCleared` (`[DataRow]`: reported failure, exception; then one Session packet) | `F1Server.Tests/Runtime/PacketProcessorFailedRemovalTests.cs` |
| AC2 | `PacketProcessorProcessPacketNextParticipantsAfterFailedRemovalRemovesSession` | same file |
| AC3 | `PacketProcessorProcessPacketSessionPacketAfterFailedRemovalStartsNoAttempt` (passes before the fix: deferred to step 6) | same file |
| AC4 | `PacketProcessorProcessPacketNewSessionAfterFailedRemovalRetriesAndRecordsNewSession` (`[DataRow]`: 1 failure, 2 failures; asserts 2 attempts) | same file |
| AC5 | `PacketProcessorProcessPacketSessionEndAfterFailedRemovalDoesNotFinishSession` (`SEND`) and `PacketProcessorProcessPacketFinalClassificationAfterFailedRemovalDoesNotFinishSession` | same file |

## Approach

All in `PacketProcessor`:

- **Flag.** `IsInvalidSession` means "removal due" until the removal succeeded. `ProcessPacket` no longer resets it;
  success sets `Session` to `null` as today.
- **Guard in one place.** `RemoveInvalidSessionFromDatabase` does nothing unless `Session` is invalid, so its callers
  need no condition of their own.
- **Live data.** The block at line 615 is skipped for an invalid session.
- **Retry.** Two further callers: `PreProcessEvents`, directly before it sets `Session = null` for a new session; and
  `ProcessPacketInternal`, after `CheckNewSession`, through a small private helper that calls it only for a
  Participants packet. The helper keeps the condition out of `ProcessPacketInternal`, whose cognitive complexity is
  near the limit of 15 (S3776). It runs before `ProcessPacket`, so the packet that first marks the session gets one
  attempt, not two.
- **Finish.** `FinishSession` returns at once for an invalid session; this covers both call sites.
- **Test seam.** `RemoveSessionWithDependants` changes from private static to internal virtual and moves to the
  *Methods* region, body unchanged. The test double overrides it, as `FailingTrackService` does for its service.

No new log line: the repository logs each failed delete, and an exception is logged with the session id.

Early draft PR: no

## Options considered

1. **Retry with each Participants packet and once at the next session's start** — chosen: at most one attempt per
   5 seconds, no timer, deterministic in replays and tests.
2. **Only keep the live data cleared, no retry** — leaves half of the issue: one short database failure keeps the
   session stored for good.
3. **Retry with every packet** — many attempts per second against a failing database, each inside the
   packet lock and each logged.
4. **Retry in a background job or with a timer** — survives the end of the session, but removes a session concurrently
   with packet processing and needs its own state and shutdown handling.
5. **Remove in one transaction with the provider's retry strategy, like `DeleteSession`** — avoids a half-removed
   session, but a failure that outlasts the strategy still needs options 1–4; a retry completes a partial removal.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Runtime/PacketProcessor.cs` | as in *Approach* |
| `F1Server.Service` | `Runtime/SessionRuntimeData.cs` | summary of `IsInvalidSession`: set until the session was removed |
| `F1Server.Tests` | `Runtime/FailingRemovalPacketProcessor.cs` | new test double |
| `F1Server.Tests` | `Runtime/PacketProcessorFailedRemovalTests.cs` | new tests |
| `F1Server.Tests` | `Runtime/PacketProcessorTestPackets.cs` | service provider creation usable for the double |

## Signatures (for the Dev's skeleton)

- `internal virtual bool RemoveSessionWithDependants(RepositoryFactory dbFactory, long sessionDbId)` in
  `PacketProcessor`; the skeleton holds its real body (moved, not stubbed), so the existing removal tests stay green.

## Test files

- New: `F1Server.Tests/Runtime/PacketProcessorFailedRemovalTests.cs` (a concern split of `PacketProcessor`), each test
  with its own unique session id.
- New double `FailingRemovalPacketProcessor` (Tester, step 5), derived from `PacketProcessor`: fails a given number of
  removals, by return value or by exception, counts the attempts, then calls the base method.
- `PacketProcessorTestPackets` (Tester): the service provider setup of `CreatePacketProcessor` becomes a method of its
  own that the double's creation reuses.

Existing call sites of a changed signature: none outside `PacketProcessor`. `PacketProcessorInvalidSessionTests` stays
unchanged and covers the successful removal.

Files no unit test can cover: none.

## Areas

- `docs/areas/telemetry-ingestion.md (+70 words)`: *Session change detection*, the network game bullet — when a failed
  removal is tried again, what happens if it never succeeds.
- `docs/areas/live-session.md (+25 words)`: *Live session state and polling* and *Live positions* — id, data, positions
  and `isLiveSession` are cleared when a session is recognized as invalid, also while its removal still fails.
- `docs/areas/sessions.md (+35 words)`: *Session lifecycle* — a session whose removal is due is never finished, so it
  stays out of the session list.

## Documentation updates

Dev, after the code is green:

- `docs/areas/telemetry-ingestion.md` as above, with a link to record 0028 there and under *Related decisions*.
- `docs/areas/live-session.md`: every sentence that ties the clearing to "is removed": the `isLiveSession` bullet, the
  bullet on clearing the data, the two positions bullets (snapshot cleared, sent as `null`) and the live view's
  parenthesis on `liveSessionId` `0`.
- `docs/areas/sessions.md`: the lifecycle bullets on *finished* and on sessions that stay unfinished.

Tester: `docs/UNIT_TESTS.md (Test doubles +30 words)`, one line for `FailingRemovalPacketProcessor`.

`docs/ARCHITECTURE.md` and `README.md`: no statement on this behavior, no change.

## Architecture check

No guarantee of `.squad/project.md` is touched: no schema, provider-specific code, hub message or contract changes.
Decision 0027 relies on the server clearing the live id and data together; this fix restores that for a failed removal.

## Security considerations

- [x] Limits on parsed input: no limits.
- [x] Exceptions that reach a user-visible message: none; a failed removal is only logged.

## Decision records

- `docs/decisions/0028-a-failed-invalid-session-removal-is-retried.md` (Proposed)

## Out of scope / follow-ups

- #753: a removed session stays in `SessionRepositoryCache`. Existing issue; it affects the successful removal too.
- #745: `_appData` is declared nullable. Existing issue; no guard is removed here.
- A session whose last attempt fails, or whose removal is due when the service stops, stays stored as unfinished and
  can be deleted through the API.

## Challenge notes

The plan's root cause and design hold up. I checked the retry, guard and finish logic against `/home/user/F1-Telemetry/F1Server.Service/Runtime/PacketProcessor.cs`, the Participants and Session processors, and the repositories. Facts 1, 2, 4, 5 and 6 are confirmed. Fact 8 is refuted. No objection changes the approach.

**Minor 1: do not change line 131 of `PacketProcessor.cs`; fact 8 is wrong.**
- `uint packetTimestamp = 0;` raises no IDE0007, because the literal is an `int`, so `var` would change the type.
- I measured this in a scratch worktree (since removed). I built `F1Server.Service` with IDE0007 raised to warning and added a control line, `uint controlProbe = 0u;`, directly below line 131.
- The build reported the control line and 29 other places. It did not report line 131 or any other line of `PacketProcessor.cs`.
- Instruction (Dev): leave out the *Analyzer* bullet of the *Approach*. Editing that line is an unrequested change with no diagnostic behind it.
- Why minor: the edit is harmless and leaving it out needs no redesign.

**Minor 2: the live positions part of AC1 passes on a wrong build unless the test sets positions first.**
- The planned AC1 test starts a session, fails the removal and sends one Session packet. `LivePositions` is only written from a Motion packet (`MotionProcessor.cs` line 59), so it would be `null` throughout.
- Instruction (Tester): make `appData.LivePositions` non-null before the failing Participants packet and assert that it is. Either process a Motion packet of the session or assign a snapshot. `F1-2025-Motion.packet` is in `/home/user/F1-Telemetry/F1Server.Tests/SampleData`; I did not check whether it produces a snapshot in this setup.
- Why minor: this is test setup only.

**Minor 3: the leftover described under *Out of scope* is incomplete.** The plan says a session whose last attempt fails "stays stored as unfinished". That is not true if the same session id returns within the same service run:
- `CheckNetworkSession` stores `IsNetworkGame = true` before the removal. It only flags a session whose stored `DbIsNetworkGame` is `0` (`ParticipantsProcessor.cs`, `CheckNetworkSession`).
- `UpdateSession` resets that stored flag only when the cached entity has it set (`SessionProcessor.cs`, `UpdateSession`). The entity in `SessionRepositoryCache` still says `false`, because the Participants processor never updates the cache.
- So the returning session is recorded and live again, is never recognized as invalid, and can be finished.
- This comes from reading the code; I did not run it. It needs both the last removal attempt to fail and the old id to return after another session. The gap exists today.
- Instruction (Dev): do not write in the area documents that such a session can never become live or finished. Limit the statement to the time its removal is due.
- Instruction (orchestrator): add this case to the follow-ups, next to #753 (same cache).
- Why minor: it is rare, already present, and outside the reported defect.

**Minor 4: "at most one attempt per 5 seconds" is session time, not clock time.**
- Packets wait in an unbounded channel (`TelemetryClient.cs` lines 94–99), and all three providers use `EnableRetryOnFailure()` (`F1ServerDbContext.cs` lines 457, 510, 567).
- If an attempt blocks for longer than 5 seconds during an outage, the Participants packets that queued up meanwhile are tried back to back. Fast replays also shorten the interval.
- Instruction (Dev): in `telemetry-ingestion.md`, write "with each Participants packet of that session" and promise no time interval.
- Decision record 0028, option 1 ("which bounds the attempts without a timer") should get the same precision if the Lead edits it anyway.
- Why minor: the behavior is acceptable, since no packets are lost and the next attempt after recovery succeeds. Only the wording overstates it.
