# 0009: Sessions on unknown tracks are not recorded

- **Status:** Accepted
- **Date:** 2026-12-09
- **Area:** Telemetry ingestion
- **Source:** Issue #728
- **Supersedes:** —

## Context

Every stored session references a track of the track list that ships with the schema; the reference is required. A
Session packet whose track number is not in that list (a track a newer game adds, or `-1`) left the reference at 0,
which matches no track: the insert failed on every Session packet of the session, each failure logged and counted as a
database error, and the session was not recorded anyway.

## Options considered

1. **Do not record the session and log one warning per session code** — no failing writes, the operator sees why the
   session is missing; the session is lost, as it is today.
2. **Add a placeholder track for the unknown number at runtime** — the session is recorded, but the track list is
   reference data the migrations seed with fixed ids: a row added at runtime can take an id a later seed needs, and
   the placeholder has no name, reference times or shape.
3. **Make the track reference optional** — a schema change for all three providers, and every page and query that
   shows or groups by track would have to handle a session without one.

## Decision

A recordable Session packet whose track number the track list does not know starts no recording; the service logs one
warning naming the session code and the track number, and evaluates nothing of the session until the session changes
(option 1). The rules are in [Telemetry ingestion](../areas/telemetry-ingestion.md#session-change-detection).

## Consequences

- Sessions on a track missing from the list stay unrecorded until a migration adds the track; the warning tells the
  operator which number is missing.
- The check runs where the recording of a session starts (`PacketProcessor`), so it is made once per session code.
