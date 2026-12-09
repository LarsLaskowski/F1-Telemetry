# 0003: The web host exports only its HTTP instrumentation

- **Status:** Accepted
- **Date:** 2026-12-09
- **Area:** Observability
- **Source:** Issue #724
- **Supersedes:** —

## Context

`F1Server.Observability` builds a tracer and a meter provider at start-up for the service's activity sources
`F1-Telemetry` and `F1-Telemetry-WebAPI` and its meter `F1-Telemetry.Metrics`. When the HTTP API runs, the web host
registers a second tracer and meter provider in its own service collection, which subscribed to the same sources and
meter besides the ASP.NET Core and HttpClient instrumentation. Every provider has its own listener and exporter, so
each service span and measurement was exported twice while the HTTP API ran. The service-level providers exist before
the web host is built, and the web host is optional ([Web API](../areas/web-api.md)).

## Options considered

1. **The web host's providers carry only the HTTP instrumentation** (ASP.NET Core and HttpClient spans, the ASP.NET
   Core and Kestrel meters); the service's sources and meter stay with the service-level providers — the smallest
   change, and the export does not depend on whether the HTTP API runs.
2. **One provider per signal, built in `F1Server.Observability` with the ASP.NET Core instrumentation** — one exporter
   per signal, but the observability project would depend on the ASP.NET Core instrumentation, and the providers are
   built before the web host's service collection exists.
3. **Hand the service's sources to the web host while it runs and leave the service-level providers without them** —
   the same span would be exported by different providers depending on the web switch, and spans before the web host
   starts would be lost.

## Decision

The web host's tracer and meter providers subscribe only to its HTTP instrumentation; the service's activity sources
and meter are exported only by the providers of `F1Server.Observability` (option 1). What each signal contains is in
[Observability](../areas/observability.md).

## Consequences

- With the HTTP API running there are still two exporters per signal, one for the service's data and one for the HTTP
  instrumentation, each exporting distinct data.
- A new activity source or meter of the service is added to the service-level providers, never to the web host's.
- Revisiting this means option 2, a single provider per signal shared by the web host.
