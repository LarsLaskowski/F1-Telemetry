# 0016: A championship track's difficulty is the AI difficulty of the session in each slot

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Championships and statistics
- **Source:** Issue #730
- **Supersedes:** —

## Context

`GET api/Championship` returns four difficulty fields per track (`qualifyingDifficulty`, `sprintQualifyingDifficulty`,
`sprintDifficulty`, `raceDifficulty`), and the Championships page has a *Difficulty* column that shows the race
difficulty when it is greater than `0`. The server never filled the fields, so the column was always empty. Every
stored session carries the AI difficulty the game reported for it.

## Options considered

1. **Fill each field with the stored AI difficulty of the session in its slot, `0` for an empty slot** — the existing
   column shows what the player raced against; one extra read of the slot sessions, no schema or contract change.
2. **Remove the fields and the column** — a smaller contract, but it drops a column the page already offers and that
   the stored data can fill.

## Decision

The four difficulty fields carry the AI difficulty stored with the session in the matching slot, and `0` when the
slot is empty (option 1). The fields are described in
[Championships and statistics](../areas/championships-statistics.md).

## Consequences

- The *Difficulty* column of the Championships page shows the race's AI difficulty without a change to the page.
- A session whose AI difficulty the game did not report counts as `0`, which the page shows as an empty cell.
