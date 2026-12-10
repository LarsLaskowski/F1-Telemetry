# 0015: The newest running championship of a game version receives its sessions

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Championships and statistics
- **Source:** Issue #730
- **Supersedes:** —

## Context

A session is assigned to "the running championship" of its game version, and a championship is running while it is
not marked finished. Nothing marks a championship finished: there is no endpoint, page or rule that sets the stored
flag. A second championship of the same game version (a new season, or another mode) therefore left two running
championships, and the server took whichever the database returned first, without an order: the assignment, the
*Add to championship* button and the championship it opened could point to different championships. A session carries
no championship mode: the game reports its game mode only from 2022 on, and the game modes do not map one to one onto
the three championship modes.

## Options considered

1. **The newest running championship of the game version (highest id) receives the sessions** — deterministic, no
   schema change, no new endpoint; creating a new season or mode moves the assignment to it, while the older one keeps
   its results and stays readable. Two championships of different modes cannot run side by side.
2. **Mark the older running championships finished when a new one is created** — the stored flag becomes true, but the
   write cannot be undone without a new endpoint, and the behavior is the same as option 1 for every reader.
3. **An action to finish a championship (endpoint and button)** — lets the player choose, but it is a new feature
   with a new mutating endpoint and a page change, and it still needs a rule while two are running.
4. **Match the session's game mode to the championship mode** — would let modes run side by side, but the game mode is
   missing before 2022 and does not map onto the championship modes.

## Decision

The assignment, `IsActiveChampionship` and `AddToChampionship` use one rule: among the championships of the session's
game version that are not marked finished, the one with the highest database id runs (option 1). The resulting
behavior is stated in [Championships and statistics](../areas/championships-statistics.md).

## Consequences

- Creating a championship ends the assignment of sessions to every older championship of the same game version,
  whatever its mode.
- The stored finished flag stays without a writer; a finish action (option 3) can be added later as a feature and
  combines with this rule.
- Which race of a weekend counts as sprint is not decided here: the assignment uses the shared rule of record 0013.
