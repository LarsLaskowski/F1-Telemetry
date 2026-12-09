# 0007: Packets of unsupported game versions are ignored before session tracking

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Telemetry ingestion
- **Source:** Issue #726
- **Supersedes:** —

## Context

The packet format in the header is the game version. Any value — 2018, 2027 or stray bytes on the UDP port — was
registered as a game version `F1 <version>` in the database, and the same packet also took part in the session change
detection: a stray packet with another session id marked the recorded session inactive and could drop its runtime
data, so recording started over with the next recordable Session packet. The supported versions are the ones the header parser knows (2019–2026).

## Options considered

1. **Ignore such a packet before game and session tracking, in the packet processor and in the statistics** — one
   check on the header protects registration, recording and the protocol; the packet is still logged raw.
2. **Only skip the registration** — the narrowest fix of the reported symptom, but a stray packet still interrupts
   a recorded session and starts a statistics session of its own.
3. **Reject such a packet like a malformed header** — reported as a processing error on the console and in the
   metrics, though the area document promises that packets of other formats are ignored without an error.

## Decision

A packet whose game version the header parser does not know is not evaluated, registers no game version and changes
neither the processor's nor the statistics' session, without an error (option 1). The supported versions follow the
header sizes in `PacketHeader.HeaderSize`; the behavior is in
[Telemetry ingestion](../areas/telemetry-ingestion.md#supported-game-versions-and-packets).

## Consequences

- Adding a game year to the header size dispatch makes it supported everywhere at once.
- Such packets are still written by the raw packet log, under their own version folder, but start no session in the
  protocol.
