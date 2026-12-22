# 0029: A sprint shootout marks only the race directly after it

- **Status:** Proposed
- **Date:** 2026-12-22
- **Area:** Sessions
- **Source:** Issue #758
- **Supersedes:** —

## Context

The shared sprint rule (record [0013](0013-one-sprint-race-rule-for-every-session-endpoint.md)) marked a race as sprint
when any earlier sprint shootout of the same track and game version was stored, so one sprint weekend relabelled every
later Grand Prix there. A stored session does not say which weekend it belongs to. The weekend structure in recorded F1
24 and F1 25 packets puts the sprint race directly after the shootout, and qualifying and the race 2 after that.

## Options considered

1. **The shootout must be the last finished session before the race** — follows the order the game sends; needs only the
   data the rule already has.
2. **No other race between the shootout and the race** — a Grand Prix after a skipped, unfinished or deleted sprint race
   would still be marked, although qualifying was driven in between.
3. **A time window** — a career weekend can stretch over weeks and two weekends can be driven in one evening, so no
   length fits.
4. **Store the weekend of each session** — exact, but a migration per provider, no value for the sessions already stored
   and no weekend structure in the packets before F1 24.

## Decision

A sprint shootout marks a race as sprint only when it is the last finished session of the same track and game version
before that race (option 1). The rule is stated in [Sessions](../areas/sessions.md).

## Consequences

- A session driven at the same track and game version between shootout and sprint race hides the shootout; the race 2 of
  the weekend, once finished, still marks the sprint race.
- A race started without practice or qualifying after a weekend that was abandoned right after its shootout is still
  marked as sprint.
- The order is confirmed for F1 24 and F1 25; no sprint weekend of F1 26 was available. A recording that shows another
  order would reopen this decision. The documented formats up to F1 23 have no sprint shootout, so there only the race 2
  rule marks a sprint race.
- Championship slots filled under the old rule are not migrated. Assigning the race again moves it from the sprint slot
  to the race slot, but only in the championship that currently receives sessions (record
  [0015](0015-the-newest-running-championship-receives-sessions.md)); older championships keep their slots.
