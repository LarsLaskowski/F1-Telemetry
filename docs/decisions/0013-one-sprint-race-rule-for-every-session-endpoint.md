# 0013: One sprint race rule over the finished sessions for every session endpoint

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Sessions
- **Source:** Issue #729
- **Supersedes:** —

## Context

The game reports the sprint race of a sprint weekend as an ordinary race; the server relabels it. The session list
applied two rules over the finished sessions (a race followed by a race 2, a race after a sprint shootout),
`Session/{id}` applied only the second over all stored sessions and to every session type, and
`SessionsOfTrack/{trackId}` applied none and left the game version and track ids empty, which the rules need.

## Options considered

1. **One shared rule, decided over the finished sessions of the same track and game version** — the list keeps its
   basis; a single session and the sessions of a track are labelled as the list labels them.
2. **One shared rule over all stored sessions, finished or not** — an abandoned sprint shootout would count, but the
   list would have to load the unfinished sessions it otherwise leaves out.
3. **Store the label when a session finishes** — one read path, but a schema change with a migration per provider,
   and existing sessions would need a backfill.

## Decision

The session list, `Session/{id}`, `SessionsOfTrack/{trackId}` and, since issue #730, the championship assignment label
a race as sprint by one shared rule that looks
only at the finished sessions of the same track and game version and changes no other session type (option 1). The
rule is stated in [Sessions](../areas/sessions.md).

## Consequences

- A race that is still running or was never finished is labelled by the finished sessions around it.
- The rule has no time window: a sprint shootout of an earlier weekend at the same track and game version still marks
  every later race there as sprint (issue #758). The championship assignment kept its own copy of the shootout rule
  until issue #730 moved it onto the shared rule.
- A rule that needs a later session (the race 2) can change the label of a stored race after the fact. The championship
  assignment follows: assigning the race 2 moves such a race from the race slot to the sprint slot (issue #730).
