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

1. **HybridCache, keyed by a change counter in `F1ServerApplicationData`** — every change point increments the counter,
   the controller reads it into the key before loading; a load that races a change stores its list under the old key,
   which no later request reads. HybridCache does not store a value whose factory throws and lets concurrent requests
   share one load.
2. **Remove the HybridCache registration, keep `IMemoryCache`** — drops a package, but `IMemoryCache` then needs its
   own registration, the documented path to a distributed cache goes, and concurrent misses each load the list.
3. **Remove the entry at every change point** — the packet processing has no access to the web host's cache, and a
   removal during a running load is undone when that load stores its stale result.
4. **No cache** — every page request would load and sort all finished sessions.

## Decision

The session list is cached through `HybridCache` under a key that contains `F1ServerApplicationData.SessionListVersion`,
which is incremented when a session finishes, is removed as invalid or a delete request was handled; a failed load is
not cached (option 1). What the list returns is in [Sessions](../areas/sessions.md).

## Consequences

- Entries of older counter values stay in memory until their 5-minute expiration.
- HybridCache serializes a mutable value: every cache hit deserializes a copy of the list, and a list larger than
  HybridCache's `MaximumPayloadBytes` (1 MiB by default) is not cached but loaded per request, with a log entry.
- A new place that changes the set of finished sessions has to increment the counter.
