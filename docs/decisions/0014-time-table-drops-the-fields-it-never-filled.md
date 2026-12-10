# 0014: The session time table drops the fields it never filled

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Sessions
- **Source:** Issue #729
- **Supersedes:** —

## Context

`GET api/Sessions/LoadSessionTimeTable/{sessionId}` returned top-level fastest sector and fastest lap fields and, per
driver, grid and finish position, fastest sector and lap times and total race time, none of which was ever filled:
every response carried `0`. The same values per driver are filled in the response's `timeTable` entries, the fastest
lap and sectors of a session in `GET api/FastestLap/FastestLapDataOfSession/{sessionId}`. The web app does not call
the endpoint.

## Options considered

1. **Remove the unfilled fields** — every returned field is filled; a client that read them only ever got `0`.
2. **Fill them** — no field disappears, but their meaning was never defined (a driver as array index or driver id,
   the unit of the total race time) and they would repeat values other fields already carry.
3. **Remove the endpoint** — less code, but it is a documented endpoint that external clients may use.

## Decision

The time table returns only fields it fills, and its `timeTable` is ordered by finish position (option 1); the
fields are listed in [Sessions](../areas/sessions.md).

## Consequences

- The response shape shrinks; no value a client could have used is lost.
- Filling such values later is a new field with a defined meaning, not the old names.
