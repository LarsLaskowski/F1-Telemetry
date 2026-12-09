# 0008: Time trial sessions stay unrecorded and the time trial processor is removed

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Telemetry ingestion
- **Source:** Issue #726
- **Supersedes:** —

## Context

Time trial sessions are never recordable, and packets are evaluated only within a recorded session, so the time trial
processor was never called by the service. It only looked up the teams of the three data sets for a tracing span and
stored nothing. The game sends the Time Trial packet only in time trial mode.

## Options considered

1. **Remove the processor and keep time trials unrecorded** — deletes dead code; the Time Trial packet is still read
   (one parser path per game year stays) and counted, and the stored data does not change.
2. **Make time trial sessions recordable** — a product change: every processor would then store time trial laps,
   participants and telemetry under rules (finish, classification, lap validity) written for race weekends, and the
   web app would list them; nothing in the issue asks for that.

## Decision

Time trial sessions remain unrecorded and the processor for the Time Trial packet is removed; the packet is read but
not evaluated (option 1). See [Telemetry ingestion](../areas/telemetry-ingestion.md#supported-game-versions-and-packets).

## Consequences

- Recording time trials later is a feature with its own processor and storage rules.
