# 0023: A subscribing client receives the current live positions snapshot from the hub

- **Status:** Accepted
- **Date:** 2026-12-11
- **Area:** Live session
- **Source:** Issue #695
- **Supersedes:** —

## Context

The broadcaster sends each snapshot once, and no snapshot is created while the session time stands still (a paused
game). A client that joined the group `LivePositions` after the last snapshot was sent therefore drew nothing until the
game continued, although the server held a current snapshot. The hub is a broadcast channel whose methods return no
data (`docs/ARCHITECTURE.md`, *Web API & real-time updates*).

## Options considered

1. **`SubscribeLivePositions` sends the current snapshot to the caller after joining the group** — one read and one
   send in the hub, the same message and handler as the broadcasts; the caller's message and a group broadcast are
   written by two senders, so their order is not guaranteed.
2. **The broadcaster sends the current snapshot to new subscribers on its next tick** — one writer keeps the order of
   all position messages; needs a queue of new connections shared by hub and broadcaster, a second registration of
   the broadcaster and up to 100 ms delay.
3. **`SubscribeLivePositions` returns the snapshot** — no ordering question for the value itself, but the hub becomes
   an RPC endpoint and the client needs a second path into its positions stream.
4. **The broadcaster repeats the unchanged snapshot periodically** — no hub change, but repeated sends to every
   subscriber while the game is paused, and a new subscriber still waits up to one period.
5. **Option 1, and the hub reads the snapshot again after its send and sends a changed one (also a cleared one) once
   more** — narrows the ordering window of option 1 but does not close it, and adds a second send and a
   race-dependent test for a case that is not observed; option 2 would close the window if it ever is.

## Decision

`SubscribeLivePositions` first registers the connection as a subscriber of the live positions
([0024](0024-live-positions-are-sent-per-connection.md)) and then sends the current snapshot, if there is one, as
`LivePositionsUpdated` to the calling connection only (option 1). The message contract is in
[Live session](../areas/live-session.md).

## Consequences

- A subscriber may receive the same snapshot twice: from the hub and from the broadcaster's next tick.
- When the snapshot is replaced or cleared in the instant between the hub's read and its send, and the
  broadcaster's message is written first, the caller shows the older snapshot until the next one is sent; after a clear
  that is the first snapshot of the next session. The window is the hub's read-to-write time against a 100 ms broadcast
  tick; option 2 would close it.
