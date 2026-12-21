# 0028: A failed invalid-session removal is retried with the Participants packets

- **Status:** Proposed
- **Date:** 2026-12-21
- **Area:** Telemetry ingestion
- **Source:** Issue #744
- **Supersedes:** —

## Context

A recorded session that turns out to be a network game is removed from the database. When that removal failed, for
example during a short database outage, the session became the live session again within the same packet, was never
removed, and was even listed as finished once it ended. The removal runs on the packet processing thread, so every
attempt against a database that does not answer delays the packets behind it.

## Options considered

1. **Retry with each Participants packet of the session and once when the next session starts** — the game sends that
   packet only every 5 seconds, which keeps the attempts few without a timer (packets that queued up or are replayed
   faster are tried back to back) and stays deterministic in replays; no attempt follows once the next session has
   started or the service has stopped.
2. **No retry, only keep the live data cleared** — simplest, but one short failure keeps the session stored for good.
3. **Retry with every packet** — removes the session soonest, but floods a failing database and the log and stalls
   packet processing.
4. **Retry in the background until it succeeds** — survives the end of the session, but removes data concurrently with
   packet processing and needs its own state and shutdown handling.
5. **One transaction with the provider's retry strategy** — avoids a half-removed session, but does not help when the
   failure outlasts the strategy.

## Decision

The session stays marked for removal until the removal succeeds, and the removal is tried again with each Participants
packet of that session and once more when the next session starts (option 1). While it is marked, the session is neither
live nor finished. The rules are in [Telemetry ingestion](../areas/telemetry-ingestion.md#session-change-detection).

## Consequences

- A database failure shorter than the session no longer leaves an invalid session behind.
- A failed attempt can leave the session partly removed; the next one completes it.
- If the last attempt fails, the session stays stored as unfinished and is not tried again: it is not in the session
  list, but the endpoints that return unfinished sessions show it until it is deleted. If its session id returns while
  the service is still running, it is recorded again and can be finished. A background retry (option 4) would close that
  gap.
