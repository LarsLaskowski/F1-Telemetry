# 0010: Packets held back after a session end are released by the next session

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Telemetry ingestion
- **Source:** Issue #728
- **Supersedes:** —

## Context

From F1 2021 on, the game sends a burst of Session History packets around the end of a session. The packet processor
holds back the packets that follow a session end until the Final Classification packet arrives, so the classification
is evaluated first and the lap history after it. Only a Final Classification packet ended the hold-back: a session
that ended without one (a practice session left early) kept every later packet queued, those of the next sessions
included, and the Final Classification packet that finished a session itself started a hold-back nothing ended.

## Options considered

1. **The first packet of another session releases the held packets, evaluated before it** — the lap history of the
   finished session is still stored, and the new session starts from its own first packet as usual.
2. **Discard the held packets at a session change** — simpler, but loses the lap history of every session that ends
   without a Final Classification packet.
3. **Release them after a time or count limit** — needs a value no measurement supports, and a limit reached in the
   middle of the burst splits it around the classification.

## Decision

Holding back starts only when a packet other than the Final Classification finished the session. It ends with the
Final Classification packet, evaluated before the held packets, or with the first packet of another session, evaluated
after them (option 1). The rules are in [Telemetry ingestion](../areas/telemetry-ingestion.md#session-change-detection).

## Consequences

- No packet of a new session waits for the classification of an earlier one.
- Packets of the finished session that arrive with no Final Classification and no further session stay queued until
  either comes or the service stops.
