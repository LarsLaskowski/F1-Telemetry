# 0027: The live view resets when the live session id is 0

- **Status:** Accepted
- **Date:** 2026-12-17
- **Area:** Live session
- **Source:** Issue #743
- **Supersedes:** —

## Context

Since #725 the server clears the live session data together with the live session id when a new session starts or an
invalid session is removed (a new session sets its own id within the same packet, so the id `0` stays visible mainly
after the removal of an invalid session), and then sends no `LiveSessionDataUpdated` until the next session's data exists. The web
app's live view took its data only from that message and from its first `GET api/LiveSessionData`, so an open view kept
the previous session on screen. The server sets the id and the data only together and clears them together, and it
repeats `IsLiveSession` with the current id every second. The live positions had the same gap, closed by
[decision 0005](0005-cleared-live-positions-are-sent-as-null.md) with a `null` message.

## Options considered

1. **The live view resets when `IsLiveSession` reports `liveSessionId` `0`** — no change to the hub contract or the
   server; the state is repeated on every tick, so a view that missed one message or got a stale first answer is put
   right within a second; it rests on the id and the data being cleared together.
2. **`LiveSessionDataUpdated` with `null` once after the data was cleared**, as decision 0005 does for the positions —
   explicit, but it changes the contract every client of the hub has to accept, needs "sent once" state in the polling
   callback, and a view that misses the one message keeps the old data.
3. **`LiveSessionDataUpdated` with default values on every tick while no data exists** — the existing handler would
   empty the time table, but the session headline loaded from the session details stays, a full payload without
   content goes to every client each second, and #725's rule that nothing is sent without data is reversed.
4. **The live view resets when `isLiveSession` is `false`** — `false` also follows a session's end, after which the
   data deliberately stays until the next session starts.

## Decision

The live view clears everything it shows, the session details included, whenever it receives a live session id of
`0` while it shows a stored session (option 1). The behavior is described in [Live session](../areas/live-session.md).

## Consequences

- The view relies on the server clearing the live session id whenever it clears the data; a change that clears one
  without the other has to revisit this decision.
- Other clients of the hub get no new message; they can apply the same rule.
