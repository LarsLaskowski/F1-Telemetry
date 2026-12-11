# 0005: A cleared live positions snapshot is sent as null

- **Status:** Accepted
- **Date:** 2026-12-09
- **Area:** Live session
- **Source:** Issue #725
- **Supersedes:** —

## Context

The server clears the live positions snapshot when a session ends, a new one starts or an invalid session is removed.
The broadcaster sent only snapshots, never their absence, so the track map kept the last positions on screen. The web
app already models "no positions" as `null` in its live positions stream.

## Options considered

1. **`LivePositionsUpdated` with `null`, once after a sent snapshot was cleared** — the web app's handler passes it on
   unchanged and the track map already draws no cars for `null`; a client that expects only snapshots has to accept
   `null`.
2. **A new message `LivePositionsCleared`** — explicit, but a second message and a second client handler for the same
   state, and clients that ignore it keep the frozen positions.

## Decision

When the snapshot that was last sent is cleared, the broadcaster sends `LivePositionsUpdated` with `null` once to
every subscribed connection (option 1). The message contract is in [Live session](../areas/live-session.md).

## Consequences

- A client of `LivePositionsUpdated` has to handle `null`.
- A snapshot that is cleared and replaced between two broadcasts is not announced as cleared; the new snapshot replaces
  it.
