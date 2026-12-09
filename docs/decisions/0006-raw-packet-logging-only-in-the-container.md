# 0006: Raw packet logging runs only in the container

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Telemetry ingestion
- **Source:** Issue #726
- **Supersedes:** —

## Context

Raw packet logging is documented as available only in the container image, under `/var/f1-telemetry`. Outside the
container, `F1SERVER_RUN_TELEMETRY_LOGGING=true` still switched it on with a leftover placeholder path
(`---path to directory---\#Version\#Session\#PacketType`), relative to the working directory and without a protocol
file. In the container, the setting without the directory printed `Activating telemetry logging` although nothing was
written.

## Options considered

1. **Refuse logging outside the container and say so on the console** — matches the documented behavior, adds no
   configuration option and no path an operator controls; a developer who wants raw packets on a workstation runs
   the image or records with the game's own tools.
2. **A configurable logging directory (`F1SERVER_TELEMETRY_LOGGING_PATH`)** — useful outside Docker, but a new
   option on every surface of the configuration (`Program.cs`, `Dockerfile`, `README.md`, tests) and an
   operator-controlled write path the File writes security area would have to confine; nobody asked for logging
   outside the container.

## Decision

Raw packet logging is switched on only in the container, only when the setting is `true` and `/var/f1-telemetry`
exists; every other combination leaves it off with a console line that names the reason (option 1). The lines are in
[Telemetry ingestion](../areas/telemetry-ingestion.md#raw-packet-logging).

## Consequences

- Outside the container the setting has no effect beyond the console line.
- Revisiting this means option 2 with its path confinement, as a feature.
