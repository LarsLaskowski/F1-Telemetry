# 0004: The session list is cached in HybridCache under a change counter

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Sessions
- **Source:** Issue #725
- **Supersedes:** —

## Context

`GET api/Sessions` loads every finished session and pages the list in memory, so the list was cached for 5 minutes
in an `IMemoryCache`. A failed load cached an empty list, and a session that finished, was removed as invalid or was
deleted stayed invisible until the entry expired. `HybridCache` was registered in the web host for a later distributed
cache ([ARCHITECTURE.md](../ARCHITECTURE.md#web-api--real-time-updates)) but used nowhere. Sessions finish and are
removed as invalid in the packet processing, which runs in the service's own service provider without the web host's
cache; both share only the `F1ServerApplicationData` singleton.

## Options considered

1. **HybridCache, one fixed key whose value carries the change counter it was loaded under** — every change point
   increments a counter in `F1ServerApplicationData`; the controller reads it before loading and reloads and overwrites
   the entry when the cached value is older, so a load that races a change costs one extra reload. One entry exists at
   a time. HybridCache does not store a value whose factory throws and lets concurrent requests share one load.
2. **HybridCache, the counter in the key** (`Sessions/{version}`) — no compare step, but one entry per counter value
   until it expires: anonymous callers that change the counter in a loop grow the memory without limit (measured in
   the plan's security review: 200 versions of a 1 MiB list held 203 MiB).
3. **Remove the HybridCache registration, keep `IMemoryCache`** — drops a package, but `IMemoryCache` then needs its
   own registration, the documented path to a distributed cache goes, and concurrent misses each load the list.
4. **Remove the entry at every change point** — the packet processing has no access to the web host's cache, and a
   removal during a running load is undone when that load stores its stale result.
5. **No cache** — every page request would load and sort all finished sessions.

## Decision

The session list is cached through `HybridCache` as one entry that carries the value of
`F1ServerApplicationData.SessionListVersion` it was loaded under; the counter is incremented when a session finishes,
is removed as invalid or is matched by a delete request, an older entry is reloaded, and a failed load is not cached
(option 1). What the list returns is in [Sessions](../areas/sessions.md).

## Consequences

- One session list entry is held at a time; a changed counter replaces it on the next request.
- A delete request that matches no session does not change the counter, so it cannot force reloads.
- The counter is per process and starts at 0, so with a distributed L2 cache an entry stored by another process or an
  earlier start can carry a higher version and is served as current until it expires; a distributed cache needs a
  version unique per process or per start.
- HybridCache serializes a mutable value: every cache hit deserializes a copy of the list. A list larger than
  `MaximumPayloadBytes` is not cached but loaded per request, and HybridCache logs that at error level on every
  request, so the web host raises the limit from the 1 MiB default to 16 MiB (about 80,000 sessions).
- A new place that changes the set of finished sessions has to increment the counter.
