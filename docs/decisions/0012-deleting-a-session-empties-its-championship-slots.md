# 0012: Deleting a session empties its championship slots in one transaction

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Sessions
- **Source:** Issue #729
- **Supersedes:** —

## Context

A championship track holds up to four sessions in its slots, referenced by keys with no delete action. Deleting a
session removed its car telemetry, laps and participants one statement after another, each committed on its own, and
then failed on the session row when a championship slot still referenced it: the session stayed without its data and
the delete answered `false`. The championship results are derived from the sessions in the slots when they are read;
no points are stored per session. There is no endpoint that removes a session from a slot or deletes a championship.

## Options considered

1. **Empty every slot that holds the session, then delete, all in one transaction** — the session can always be
   deleted; the championship shows an empty result for that slot until another session is assigned.
2. **Refuse the delete up front while a slot holds the session** — the championship keeps its result, but without
   an endpoint to unassign it the session can never be deleted.
3. **Only wrap the existing steps in a transaction** — no partial delete any more, but a championship session still
   cannot be deleted.

## Decision

A delete empties every championship slot that holds the session and removes the session with all its data in one
database transaction, begun inside the provider's retrying execution strategy and committed only when every step
succeeded (option 1). The resulting behavior is in
[Sessions](../areas/sessions.md) and [Championships and statistics](../areas/championships-statistics.md).

## Consequences

- A failed delete leaves the session complete, so the session list and the cache are no longer left with half a
  session; the session list is still read again after every delete request that matched a session.
- The providers retry transient failures, and a retrying strategy rejects a transaction begun outside it; the whole
  delete therefore runs as one retryable unit that starts from an empty change tracker.
- The in-memory provider of the unit tests ignores transactions: tests show that the delete runs inside the execution
  strategy, the all-or-nothing commit is checked by review.
- A deliberately deleted session silently changes the championship table; a confirmation in the app that names the
  championship would need the app to know the assignment before deleting.
