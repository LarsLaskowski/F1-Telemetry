# 0002: Invalid observability settings skip the signal

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Observability
- **Source:** Issue #724
- **Supersedes:** —

## Context

An `F1SERVER_OTLP_*_URL` value that was not an absolute URI threw an unhandled `UriFormatException` while the
exporters were built at start-up, so a typo in a monitoring setting ended the service before it received any
telemetry. `F1SERVER_OTLP_TARGET` accepted any integer; values other than `1` and `3` sent the service's spans to the
console and the HTTP spans nowhere, while metrics and logs still went over OTLP to their endpoints; the README
called any numeric target enough, its table and the area document only `1` and `3`. Observability is opt-in: the service works without a collector
([ARCHITECTURE](../ARCHITECTURE.md#observability)). The issue accepts either skipping the signal with a report or
refusing the start with a clear message. Component logs reach the console only when OTLP logging is configured, so a
report through the logger can be invisible.

## Options considered

1. **Report on the console and leave the signal off** — the service keeps receiving and storing telemetry; the
   other signals stay independent. The report is one line at start-up, which an operator can miss.
2. **End the service with exit code 1**, as [0001](0001-storage-start-up-problems-end-the-service.md) does for the
   database — visible, but a monitoring typo would stop storage, and a container with `restart: unless-stopped` would
   restart in a loop; 0001 ends the service because storage is its purpose, which observability is not.
3. **Fall back to the console exporter** — metrics and logs have no console path, and the destination would change
   silently.

## Decision

A set endpoint variable whose value is not an absolute `http` or `https` URL, and a set `F1SERVER_OTLP_TARGET` other
than `1` or `3`, are reported on the standard error output; the affected signal (for the target: OpenTelemetry as a
whole) stays off and the service starts (option 1). The messages and the accepted values are in
[Observability](../areas/observability.md).

## Consequences

- A misconfigured signal is missing from the collector until the setting is fixed and the service restarted; the
  start-up output says which variable is wrong without printing its value.
- A deployment with a target other than `1` or `3` and a metrics or logging endpoint, which exported metrics and
  logs before, now exports nothing and gets the target line on the error output. Only `1` and `3` were documented
  values and the Docker image sets `3`, so this counts as a fix, not a breaking change.
- `GET api/serverhealth` does not check a signal that is off, so it stays healthy with an invalid endpoint.
- Revisiting this means making observability a required part of a deployment.
