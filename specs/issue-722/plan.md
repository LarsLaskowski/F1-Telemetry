# Plan: Storage start-up fails silently and PostgreSQL ignores a host without port

Source: Issue #722
Tier: security — the fix changes when the HTTP listener starts (network exposure: a host without a database name no
longer switches the anonymous API on) and adds a new console output of database errors next to the credentials.
Security areas touched: Database credentials (`F1SERVER_DB_*` in `F1Server/Program.cs` and
`F1Server.Db/Entity/F1ServerDbContext.cs`: new console output of the start-up error); Anonymous Web
API and `/live` hub (the condition that starts the HTTP API in `F1Server/Program.cs`).

## Problem / root cause

1. **PostgreSQL host without port.** `ConfigurePostgreSql` (`F1Server.Db/Entity/F1ServerDbContext.cs:409-422`)
   starts from `serverName = "localhost"` and replaces it only inside `if (… Server.Contains(':'))`; a bare `db` never
   reaches the connection string. MariaDB (`:279-293`) starts from the configured value and is correct.
2. **Silent, permanent start-up failure.** `TelemetryClient.Startup` (`F1Server.Service/TelemetryClient.cs:195-231`)
   catches every exception of `RepositoryFactory.InitDatabase` and of the cache loading, stores it in `LastError` and
   logs it through `_applicationData.Logger`, which is `NullLogger.Instance` (`F1Server.Data/F1ServerApplicationData.cs:53`)
   unless `ObservabilityConfiguration.ConfigureLogging` ran. `Startup` returns `void` and `Program.Main` (`:60`) goes
   on to `StartProgram`. The context pool is a `Lazy<…>` (`F1Server.Db/Entity/RepositoryFactory.cs:23`) in the default
   `ExecutionAndPublication` mode, which caches an exception of `CreateContextPool` → `BuildOptions` →
   `DetectServerType` (invalid type, `:253-271`) for the process lifetime. MariaDB: a failed version probe (`:313-332`)
   leaves `dbServerVersion` `null`, which is passed to `UseMySql` (`:341`); the pool is built once with it.
3. **Web switch and database name.** `Program.CheckDatabaseConfiguration` (`F1Server/Program.cs:96-155`) sets
   `activateWeb` inside `if (F1SERVER_DB_HOST set)` regardless of `hasDatabase`, so host + `F1SERVER_WEB=true` without
   `F1SERVER_DB_NAME` starts the API with `useDatabase` false (no migration) while `ConfigureOptions` (`:196-199`) falls
   back to the database name `f1telemetry`.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | PostgreSQL bare host connects to `localhost` | `F1ServerDbContext.cs:409-422` | confirmed |
| 2 | The README Compose example (PostgreSQL, `F1SERVER_DB_HOST: db`) is affected | `README.md:54-55` | confirmed |
| 3 | MariaDB bare host and non-numeric port fall back to `3306` | `F1ServerDbContext.cs:279-293` | confirmed |
| 4 | Start-up errors go only to a logger that is `NullLogger` without OTLP logging | `TelemetryClient.cs:204-211`, `F1ServerApplicationData.cs:53`, `ObservabilityConfiguration.cs:173-194` | confirmed |
| 5 | The service keeps receiving after a failed start-up | `Program.cs:60-62`: `Startup()` is `void`, `StartProgram` follows | confirmed |
| 6 | The pool's `Lazy` caches an exception for the process | `RepositoryFactory.cs:23` (`new(CreateContextPool)`, default `LazyThreadSafetyMode.ExecutionAndPublication`, documented to cache exceptions) | confirmed |
| 7 | The issue's path `F1Server.Db/RepositoryFactory.cs` | the file is `F1Server.Db/Entity/RepositoryFactory.cs` | refuted |
| 8 | MariaDB unreachable at start leaves the version `null` and it is passed on (what `UseMySql` then does is not needed: the fix throws before it) | `F1ServerDbContext.cs:313-341` | confirmed |
| 10 | `F1SERVER_WEB` is honoured only with `F1SERVER_DB_HOST` set; a missing name still activates it | `Program.cs:103-148` | confirmed |
| 11 | A missing `F1SERVER_DB_NAME` falls back to `f1telemetry` | `F1ServerDbContext.cs:196-199`; kept for design-time tools (`dotnet ef`), unreachable from the service once `Program` validates | confirmed |
| 12 | No foreground thread keeps the process alive after `Main` returns | no `new Thread` in the server projects; timers and `Task.Run` use pool threads | confirmed |
| 13 | EF retries transient connection errors during `Migrate` for all three providers; the MariaDB / MySQL version probe before it is not retried | `EnableRetryOnFailure()` at `:346`, `:399`, `:469`; probe `:315-330` | confirmed |
| 14 | A refused connection to `127.0.0.1:1` (MySqlConnector) and `127.0.0.2:5432` (Npgsql) fails within a second on Linux CI | to verify: the Tester reports the run time of the AC1/AC3 tests in step 5 | unverified |
| 15 | Provider exception texts of a failed login or connection never contain the password | Security's probe in step 3 (MySqlConnector 3.0.0, Npgsql 11.0.0, SqlClient 7.1.1: refused, unknown host, login failure; `ex.ToString()` checked) — all `False`; SqlClient login failure by reading its strings only | confirmed |
| 18 | Disposing `ObservabilityConfiguration` flushes traces and metrics; disposing the `LoggerFactory` of `F1ServerApplicationData` disposes its OpenTelemetry and console logger providers, which export or write the queued records | to verify: the AC6 manual run shows the `Error initializing database connection!` record of the console logger before the exit (Reviewer, step 8); the trace and meter side is read in `ObservabilityConfiguration.cs:209-220` (`ForceFlush`, `Shutdown`) | unverified |
| 19 | `LoggerFactory.CreateLogger` throws `ObjectDisposedException` after `Dispose` | to verify: the Tester's AC10 test fails on the skeleton and passes on the implementation (step 5/6) | unverified |
| 16 | `restart: unless-stopped` restarts a container after exit code 1 | Docker documents it restarts on any exit unless stopped by the user; `README.md:47` uses it | confirmed |
| 17 | `F1Server.Db` exposes no internals to the tests yet | no `InternalsVisibleTo` in `F1Server.Db` | confirmed |

Related defects found on the way (not fixed here, see *Out of scope*): an IPv6 literal (`::1`, `[::1]:5432`) is split
at its first colon for MariaDB and PostgreSQL; a telemetry port failure in the container ends `Main` with exit code 0,
so a `restart: on-failure` policy does not restart it.

## Acceptance criteria

- AC1: With `F1SERVER_DATABASE_TYPE=3` and `F1SERVER_DB_HOST` without a colon, the PostgreSQL connection string uses
  that host and port `5432`.
- AC2: `F1ServerDbContext.SplitServerAddress(server, defaultPort)` returns `(host, port)` for `host:port` with a numeric
  port, `(server, defaultPort)` without a colon, `(host, defaultPort)` for a non-numeric or empty port, and
  `("localhost", defaultPort)` for a blank value; MariaDB and PostgreSQL both use it (MariaDB default `3306`,
  PostgreSQL `5432`).
- AC3: With `F1SERVER_DATABASE_TYPE=1` and an unreachable server, `BuildOptions` throws `DbException` with the message
  `The MariaDB / MySQL server version could not be read` and the connection error as inner exception; `UseMySql` is
  never called with a `null` version.
- AC4: `TelemetryClient.Startup(Action initializeDatabase)` returns `false`, sets `LastError` to the exception text and
  loads no reference data when `initializeDatabase` throws; it returns `true` when it succeeds; without a database it
  returns `true` and never calls `initializeDatabase`. `Startup()` delegates to it.
- AC5: `Program.WriteDatabaseStartupFailure(lastError)` writes to standard error exactly the line
  `Database start-up failed, the service stops:` followed by one `WriteLine` of `lastError` unchanged (no mask:
  *Security review*).
- AC6: `Main` returns `1` without opening the telemetry ports when `Startup()` returns `false`, after calling
  `WriteDatabaseStartupFailure(telemetryClient.LastError)` and then `ShutdownObservability(serviceProvider)` (AC10);
  otherwise it returns `0` as today.
- AC7: `Program.CheckDatabaseConfiguration()` returns `Configured` when `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME` are
  both non-blank (report lines as today, without the `Database name not exists!` branch), `NotConfigured` when both
  are blank or unset (writes `   Database information not exists!`), and `Incomplete` when exactly one is set, writing
  only `Database configuration incomplete, the service stops: F1SERVER_DB_NAME is not set` (or
  `… F1SERVER_DB_HOST is not set`) to standard error. `Main` returns `1` for `Incomplete` before building the service
  provider.
- AC8: `Program.CheckWebConfiguration(hasDatabase)` returns `true` and writes `   Activating web interface` when
  `F1SERVER_WEB` is `true` (any case) and `hasDatabase`; returns `false` and writes
  `   No web interface: F1SERVER_WEB needs F1SERVER_DB_HOST and F1SERVER_DB_NAME` when `F1SERVER_WEB` is `true` without
  database; returns `false` and writes `   No web interface` otherwise.
- AC10: `Program.ShutdownObservability(serviceProvider)` disposes the `ObservabilityConfiguration` of the provider
  (flushing traces and metrics) and the `LoggerFactory` of its `F1ServerApplicationData` when one is set, so the
  start-up failure's log record, span and error count are exported before the process ends; with no `LoggerFactory`
  set it disposes only the configuration and does not throw.
- AC9: `docs/areas/storage.md`, `web-api.md`, `deployment.md`, `README.md` and `docs/ARCHITECTURE.md` state the new
  behavior as *Documentation updates* lists it.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `F1ServerDbContextBuildOptionsPostgreSqlHostWithoutPortUsesHostAndDefaultPort` (type `3`, host `127.0.0.2`: `ConnectionString` contains `Host=127.0.0.2` and `Port=5432`) | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC2 | `F1ServerDbContextSplitServerAddressReturnsHostAndPort` (`[DataRow]`: `db`, `db:6543`, `db:abc`, `db:`, ` `, each for `3306` and `5432`) | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC3 | `F1ServerDbContextBuildOptionsMariaDbUnreachableThrowsDbException` (type `1`, host `127.0.0.1:1`) | `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` |
| AC4 | `TelemetryClientStartupFailingInitializationReturnsFalse`, `TelemetryClientStartupSucceedingInitializationReturnsTrue`, `TelemetryClientStartupWithoutDatabaseSkipsInitialization` | `F1Server.Tests/TelemetryClientStartupTests.cs` |
| AC5 | `ProgramWriteDatabaseStartupFailureWritesHeaderAndError` | `F1Server.Tests/ServerProgramDatabaseConfigurationTests.cs` |
| AC6 | manual: the Reviewer runs the Release build of the stamped head (`dotnet F1Server/bin/Release/net11.0/F1Server.dll`, `DOTNET_RUNNING_IN_CONTAINER` unset) twice — `F1SERVER_DATABASE_TYPE=7`, `F1SERVER_DB_HOST=db`, `F1SERVER_DB_NAME=x`; and type `1`, host `127.0.0.1:1`, name `x`, password `s3cret`, both runs with `F1SERVER_OTLP_TARGET=1` and `F1SERVER_OTLP_LOGGING_URL=http://127.0.0.1:4317` (no collector: the console logger the logging setup adds shows the record) — and reports exit code `1`, the first standard-error line of AC5, the `Error initializing database connection!` record on the console before the process ends, the time to exit, and that `s3cret` is absent from the output | — |
| AC7 | `ProgramCheckDatabaseConfigurationHostAndNameReturnsConfigured`, `ProgramCheckDatabaseConfigurationNothingSetReturnsNotConfigured`, `ProgramCheckDatabaseConfigurationOnlyOneSetReturnsIncomplete` (`[DataRow]` for each missing variable), `ProgramMainIncompleteDatabaseConfigurationReturnsOne` | `F1Server.Tests/ServerProgramDatabaseConfigurationTests.cs` |
| AC8 | `ProgramCheckWebConfigurationWithDatabaseActivatesWeb`, `ProgramCheckWebConfigurationWithoutDatabaseWritesReason`, `ProgramCheckWebConfigurationNotEnabledReturnsFalse` (`[DataRow]`: unset, `false`, `yes`) | `F1Server.Tests/ServerProgramDatabaseConfigurationTests.cs` |
| AC10 | `ProgramShutdownObservabilityDisposesLoggerFactory` (real `LoggerFactory.Create(_ => { })` in `F1ServerApplicationData`: `CreateLogger` then throws `ObjectDisposedException`), `ProgramShutdownObservabilityWithoutLoggerFactoryDoesNotThrow` | `F1Server.Tests/ServerProgramDatabaseConfigurationTests.cs` |
| AC9 | check: the Reviewer reads the five documents against the code in step 8 | — |

Every test that sets an environment variable (`F1SERVER_DATABASE_TYPE`, `F1SERVER_DB_HOST`, `F1SERVER_DB_NAME`,
`F1SERVER_WEB`) restores the value it found in a `finally`; `F1SERVER_DATABASE_TYPE` goes back
to `99`. Console output is captured with `Console.SetOut`/`Console.SetError` and restored in `finally`, as
`ServerProgramTests.InvokeWriteStatistics` does. AC3's and AC1's tests leave the already built context pool
untouched: `BuildOptions` builds options only.

## Approach

**Host and port (AC1, AC2).** One helper `SplitServerAddress` in `F1ServerDbContext` replaces both inline splits: blank
→ `Localhost`; no colon → value and default; else split at the first colon, host the left part, port `uint.TryParse` of
the right part or the default (today's MariaDB rule). `ConfigureMariaDb` calls it with `3306`, `ConfigurePostgreSql`
with `5432`. SQL Server keeps the raw value. `[assembly: InternalsVisibleTo("F1Server.Tests")]` goes at the top of
`F1ServerDbContext.cs`, as the other projects do.

**MariaDB version (AC3).** In the probe's `catch`, after `RecordConfigurationError` and the log call, throw
`new DbException(MariaDbVersionUnreadable, ex)`; in the cached-version branch, a failed `TryParse` logs as today and
throws `new DbException(MariaDbVersionUnreadable)`. `MariaDbVersionUnreadable` is a private constant
`"The MariaDB / MySQL server version could not be read"`. The exception leaves `BuildOptions`, so the pool's `Lazy`
fails, `Startup` returns `false` and the process ends (AC6); no `null` version reaches `UseMySql`.

**Start-up result (AC4).** `public bool Startup()` returns `Startup(InitializeDatabaseSchema)`; a new private
`InitializeDatabaseSchema()` holds today's `using (RepositoryFactory.InitDatabase(_serviceProvider)) { InitDatabase(); }`.
`internal bool Startup(Action initializeDatabase)` holds today's body with the call replaced and returns
`string.IsNullOrEmpty(LastError)`. Logging, activity and cache loading stay as they are. The `Lazy` stays: the process
ends after a failure, so no cached exception outlives it (decision record 0001).

**Program (AC5–AC8).** `Main` becomes `public static int Main(string[] args)`:

1. after the two start lines, `var databaseState = CheckDatabaseConfiguration();` — `Incomplete` → `return 1`;
2. `var activateWeb = CheckWebConfiguration(databaseState == DatabaseConfigurationState.Configured);`
3. service provider, observability, telemetry and the client as today (`hasDatabase` is
   `databaseState == Configured`);
4. `if (telemetryClient.Startup() == false)` → `WriteDatabaseStartupFailure(telemetryClient.LastError)`, then
   `ShutdownObservability(serviceProvider)`, `return 1` (no key wait, no ports opened);
5. `StartProgram` and the rest as today, `return 0`.

`ShutdownObservability` resolves `ObservabilityConfiguration` and calls `Dispose()` (its `ForceFlush`/`Shutdown` of
the trace and meter providers, `ObservabilityConfiguration.cs:209-220`), then `F1ServerApplicationData.LoggerFactory?
.Dispose()`; the `TelemetryClient-Startup` activity has ended with `Startup`'s `using` before. Both singletons are
registered as instances (`Program.cs:165-166`), so disposing the `ServiceProvider` would not dispose them. The flush
runs on this failure path only; the normal exit is unchanged. An unreachable OTLP endpoint can delay the exit by the
exporter's timeout, which the AC6 run reports. Console layout, all other report lines unchanged:

- `Configured`: `Database information found:`, `   Database host: …`, `   Database name: …`, the user and password
  lines as today; `NotConfigured`: `   Database information not exists!` (stdout).
- `Incomplete`: the single AC7 line on standard error, nothing on stdout from this method.
- Web: the AC8 line on stdout, printed in every state except `Incomplete`.
- Start-up failure: the two AC5 writes on standard error.

**New type.** `F1Server/DatabaseConfigurationState.cs`, `internal enum DatabaseConfigurationState` with
`NotConfigured` (0), `Configured`, `Incomplete`, XML docs on every value.

Early draft PR: no

## Options considered

- Defect 2: end the service with exit code 1 (chosen) against an in-process retry with a resettable pool and against
  running on without storage — reasons in decision record 0001.
- Incomplete configuration: fatal (chosen) against "no database plus a warning" — record 0001.
- `F1SERVER_WEB=true` without database: no HTTP API with a printed reason (chosen) against a fatal error, which would
  stop the image's default telemetry-only container — record 0001.
- Printing `LastError` as it is (chosen, fact 15 confirmed) against masking the password in it, which leaks a weak
  password through the position of `***` (*Security review*), or printing only a fixed text, which hides the reason an
  operator needs.
- Flushing observability on the failure path (chosen, *Challenge* 1) against returning at once, which drops the OTLP
  record, span and metric of the failure.
- Host parsing: one shared helper (chosen) against fixing `ConfigurePostgreSql` alone, which leaves two copies of the
  same split.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Db` | `Entity/F1ServerDbContext.cs` | `SplitServerAddress`, both providers use it, MariaDB throws on an unreadable version, `InternalsVisibleTo` |
| `F1Server.Service` | `TelemetryClient.cs` | `Startup` returns `bool`, internal overload with the initialization delegate |
| `F1Server` | `Program.cs` | `Main` returns `int`; `CheckDatabaseConfiguration`, `CheckWebConfiguration`, `WriteDatabaseStartupFailure`, `ShutdownObservability` |
| `F1Server` | `DatabaseConfigurationState.cs` (new) | enum |

## Signatures (for the Dev's skeleton)

- `internal static (string Host, uint Port) SplitServerAddress(string server, uint defaultPort)` — `F1ServerDbContext`, region *Static methods*
- `public bool Startup()` — `TelemetryClient`, replaces `public void Startup()`
- `internal bool Startup(Action initializeDatabase)` — `TelemetryClient`
- `public static int Main(string[] args)` — `Program`, replaces `public static void Main(string[] args)`
- `internal static DatabaseConfigurationState CheckDatabaseConfiguration()` — `Program`
- `internal static bool CheckWebConfiguration(bool hasDatabase)` — `Program`
- `internal static void WriteDatabaseStartupFailure(string? lastError)` — `Program`
- `internal static void ShutdownObservability(IServiceProvider serviceProvider)` — `Program`
- `internal enum DatabaseConfigurationState` — `F1Server/DatabaseConfigurationState.cs`, values `NotConfigured`, `Configured`, `Incomplete`

Deleted: `private static bool CheckDatabaseConfiguration(out bool activateWeb)` is removed (replaced by the two methods
above). Every new or changed member gets the default skeleton body (no existing test calls `Main` or `Startup`). The
`InternalsVisibleTo` attribute and the enum are real in the skeleton, so no test is deferred for them.

## Test files

- `F1Server.Tests/Repositories/F1ServerDbContextTests.cs` (new)
- `F1Server.Tests/TelemetryClientStartupTests.cs` (new)
- `F1Server.Tests/ServerProgramDatabaseConfigurationTests.cs` (new)

Existing test code that calls a changed signature: none (no test calls `Main`, `Startup` or
`CheckDatabaseConfiguration`).

Files of the change no unit test can cover: `F1Server/Program.cs` is already excluded from the coverage measure
(`COVERAGE_EXCLUDES`, `sonar.coverage.exclusions`); its new methods are still tested by AC5, AC7, AC8 and AC10, and `Main`'s
start-up-failure exit by the manual AC6 run. `F1Server/DatabaseConfigurationState.cs` has no executable line. No new
exclusion.

## Areas

- `docs/areas/storage.md` (+180 words): *Connection settings* — the database is configured with host **and** name;
  exactly one of them ends the service with the AC7 message and exit code 1; PostgreSQL host format `host` or
  `host:port`, default `5432` for a missing or non-numeric port. New subsection *Start-up failure* under *Behavior*:
  an invalid type, an unreadable MariaDB / MySQL version, an unreachable server, a failed migration or reference data
  load prints the AC5 lines and ends the service with exit code 1, after the configured OpenTelemetry output is
  flushed; the service does not retry itself, a container restart policy starts it again. Transient connection errors
  are retried by the database client during the migration, for PostgreSQL also while its server is not reachable
  yet (six retries, about a minute); MariaDB / MySQL reads
  the server version first, without retry, so a MariaDB / MySQL server that is not reachable yet ends the service at
  once. *Limits and errors*: the bullet "When the startup migration fails … unhealthy" is
  replaced by the ending; the invalid-type bullets end the service. *Related decisions*: link 0001.
- `docs/areas/web-api.md` (+30 words): *When the HTTP API runs* — host **and** name and `F1SERVER_WEB=true`; with
  `F1SERVER_WEB=true` and no database the AC8 reason line.
- `docs/areas/deployment.md` (+35 words): line 31 adds that an incomplete database configuration or a failed database
  start-up ends the process with exit code 1 and stops the container (a restart policy restarts it); line 95
  "without database host" → "without a complete database configuration".

## Documentation updates

All by the Dev, after the code is green:

- the three area documents as *Areas* says;
- `README.md` *Service configuration*: `F1SERVER_DB_HOST` — `host` or `host:port` for MariaDB/MySQL and PostgreSQL
  (the provider's default port without one), SQL Server data source syntax for MSSQL; `F1SERVER_DB_NAME` — required
  together with `F1SERVER_DB_HOST`; `F1SERVER_WEB` — needs both database variables; one sentence after the table
  that a database that cannot be started, or only one of the two variables, stops the service (link
  `docs/areas/storage.md`); one sentence after the Compose example that on a fresh stack the service may stop once
  while the database is still starting and `restart: unless-stopped` starts it again (the example keeps
  `depends_on: - db`; a `healthcheck` would rest on behavior of the database image no run has shown);
- `docs/ARCHITECTURE.md` *Data access*: after "the automatic migration at startup is described in Storage" one
  sentence that a database start-up failure ends the service, linking decision record 0001;
- `.squad/project.md`: none — the *Database credentials* entry ("never logged") stays true (fact 15).
- Sweep done: `observability.md` *Console output* ("Passwords and tokens are never printed") stays true;
  `telemetry-ingestion.md:74` and `:149` link Storage and stay true; `web-api.md` health bullets stay true.
- The PR description names the behavior change (a service that ran without storage now stops) for the release notes.

## Architecture check

Multi-database support is preserved: the host helper serves MariaDB and PostgreSQL, SQL Server is unchanged, no schema
change. The *Data access* flow gains one rule (start-up failure ends the process), linked to record 0001. Controllers,
hub and caches are untouched; only the condition that starts web hosting changes. No guarantee of
`.squad/project.md` is weakened.

## Security considerations

- [x] No limits: the change parses only the operator's own environment variables.
- [x] User-visible failure texts: `Database configuration incomplete, the service stops: <variable> is not set` (fixed
  text) and `Database start-up failed, the service stops:` followed by `TelemetryClient.LastError`, the `ToString()`
  of the `DbException` (wrapping provider exceptions of MySqlConnector, Npgsql or SqlClient), `NotSupportedException`
  or `InvalidOperationException` of `F1ServerDbContext`, or of a cache loading error, unchanged. Fact 15 (Security's
  measurement) shows no provider text carries the password. Both go to the console only, never to an HTTP response.
- The HTTP listener now starts in fewer cases (never with an incomplete or missing database configuration); no case
  starts it that did not before.

## Decision records

- `docs/decisions/0001-storage-start-up-problems-end-the-service.md` (Proposed)

## Out of scope / follow-ups

Follow-up issues for the orchestrator to create:

- *IPv6 database host is split at its first colon* — body: `F1ServerDbContext.SplitServerAddress` (from #722) splits
  `::1` or `[::1]:5432` at the first colon for MariaDB and PostgreSQL; a bracketed IPv6 form should be parsed.
- *Telemetry port failure in the container exits with code 0* — body: `Program.StartProgram` returns after `Error start
  receiving` and `Main` ends with `0`, so `restart: on-failure` does not restart the container; return `1` as the
  database start-up failure does since #722.

## Challenge

1. **major — the early `return 1` drops the failure's OTLP log record, span and metric.** Accepted. `Main` calls the
   new `Program.ShutdownObservability(serviceProvider)` after the console report and before `return 1`: it disposes
   `ObservabilityConfiguration` (flush and shutdown of trace and meter providers) and
   `F1ServerApplicationData.LoggerFactory` (AC10, *Approach* step 4). AC6 names the call, and its manual run sets an
   OTLP logging URL and checks that the failure record reaches the console logger before the exit (facts 18, 19).
2. **minor — the retry sentence is wrong for MariaDB / MySQL.** Accepted. Fact 13, the storage.md text under *Areas*
   and record 0001 now say that the client retries during the migration (PostgreSQL also while its server is not reachable
   yet, measured in review round 1), and that
   MariaDB / MySQL ends the service at once when its server is unreachable at start. The README gets a sentence after
   the Compose example that a fresh stack may restart the service once (*Documentation updates*); a `healthcheck`
   with `condition: service_healthy` was not chosen because no run has shown the database image's check command in
   this example.

## Security review

Security approved the plan; fact 15 is now confirmed by its measurement (SqlClient login failure by reading only).

1. **non-blocking — the literal-substring mask leaks a weak password through the position of `***`.** Decided: the
   mask is dropped, neither a minimum length nor an accepted risk. A minimum length does not help in the reported case
   (password equal to the user `f1telemetry`, eleven characters), and the mask only ever matched when a provider text
   contained the password, which fact 15 shows none does; with the mask gone, the output reveals nothing about the
   password. AC5 now prints `LastError` unchanged, its two mask tests become one, `WriteDatabaseStartupFailure` loses
   its second parameter, the AC6 run still checks that `s3cret` is absent, and record 0001's *Consequences* says so.
   The residual (a SqlClient login failure checked by reading only) is stated in fact 15.
