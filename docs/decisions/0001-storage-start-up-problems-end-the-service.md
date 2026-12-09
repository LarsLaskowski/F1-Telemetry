# 0001: Storage start-up problems end the service

- **Status:** Proposed
- **Date:** 2026-12-09
- **Area:** Storage
- **Source:** Issue #722
- **Supersedes:** —

## Context

A configured database that could not be started — an invalid `F1SERVER_DATABASE_TYPE`, an unreachable server, a
failed migration — was caught and written only to the OpenTelemetry logger, which is a null logger unless OTLP logging
is configured. The service kept receiving telemetry without storing it, and the context pool, built once per process,
kept every later database access failing until a restart. A database host without a database name was treated as "no
database", yet still switched the HTTP API on, which then queried a default database that was never migrated. The
issue asks for a visible report and either a retry or the end of the service, and for a consistent check of the web
switch and the database name.

The service Docker image sets `F1SERVER_WEB=true` by default, and the README's Compose example runs the service with
`restart: unless-stopped`. The database clients already retry transient connection errors during the migration.

## Options considered

1. **Report on the console and end the service with a non-zero exit code** — one start-up attempt per process, so
   no cached failure survives; a container restart policy provides the retry with Docker's own back-off. A host
   without a restart policy stays stopped, which is visible.
2. **Retry inside the process with a back-off** — needs a context pool and a server version that can be reset, keeps
   reception and the HTTP API in a half-started state meanwhile, and never heals an invalid provider type, so a
   configuration error would still need a second path that ends the service.
3. **Keep running without storage and only print the error** — the console line is easy to miss, the health
   endpoints stay unhealthy for the whole run and the received data is lost: the silent failure the issue reports.
4. **Treat a host without a name (or a name without a host) as "no database" and print a warning** — the operator
   clearly meant to store data; running without storage repeats option 3.
5. **Make `F1SERVER_WEB=true` without a database configuration a fatal error** — the image sets that value by default,
   so a container used only for raw packet logging or the InfluxDB export would stop.

## Decision

A configured database that cannot be started, and a database configuration that names only one of host and database
name, end the service with exit code 1 after a message on the console (option 1, and option 4 rejected). The HTTP API
starts only with a complete database configuration; `F1SERVER_WEB=true` without one leaves the service running
without HTTP API and says so (option 5 rejected). The exact behavior is in [Storage](../areas/storage.md) and
[Web API](../areas/web-api.md).

## Consequences

- The service no longer runs in a state where storage silently does nothing; an operator without a restart policy
  must restart it by hand once the database is available.
- Raw packet logging and the InfluxDB export stop together with the service when its configured database fails.
- The printed error is the full exception text of the failure, with the configured password masked, so it can name
  hosts and database names; it goes only to the console, never to an HTTP response.
- Revisiting this means a resettable context pool (option 2) or a degraded mode with its own health state.
