# 0024: Live positions are sent per connection, with at most one pending send each

- **Status:** Accepted
- **Date:** 2026-12-11
- **Area:** Live session
- **Source:** Issue #696
- **Supersedes:** —

## Context

The broadcaster awaited one SignalR group send per tick. A group send completes only when the write to every member
has been flushed, and a connection whose client stopped reading (a sleeping laptop, a dropped Wi-Fi link) does not
drain until SignalR aborts it: at least the client timeout, and never for a client that keeps pinging without reading.
During that time no viewer received live positions. The `/live` hub is anonymous, so anyone can cause this.

## Options considered

1. **Skip new snapshots while the group send is pending** — small change, but every viewer still waits for the
   stalled connection; the visible symptom stays.
2. **Send to each subscribed connection separately, with at most one pending send per connection** — only the stalled
   connection misses snapshots and gets the latest one once it drains; one serialization per subscriber and tick; a
   registry of subscriptions fed by the hub replaces the SignalR group.
3. **Send every snapshot to the group without waiting** — viewers stay current, but writes to a stalled connection
   queue up inside SignalR without bound.
4. **Keep the group beside a registry** — two sources of membership that can disagree, the group no longer read.
5. **Abort slow connections or time out the send** — out of scope of the issue, and a timeout value to tune.
6. **Forget a connection on unsubscribe** — a subscribe/unsubscribe loop could start a new send to a stalled
   connection every tick.

## Decision

The broadcaster sends each snapshot to every subscribed connection separately and never waits for a send; a
connection whose previous send is still pending skips the snapshot (option 2). A connection's subscription state is
kept from its first subscribe until it disconnects, so it never has more than one broadcaster send pending. The
behavior is described in [Live session](../areas/live-session.md).

## Consequences

- A stalled viewer delays only itself; the others keep receiving every snapshot.
- Each subscriber costs one serialization of the snapshot per tick instead of one per tick for all.
- The server holds one subscription entry per subscribed connection until it disconnects.
- A subscriber may receive the current snapshot twice after subscribing, as [0023](0023-a-subscribing-client-receives-the-current-snapshot.md) already allows.
- The `/live` broadcasts of `LiveSessionController` still send to all clients without waiting; a follow-up issue
  applies the same rule there.
