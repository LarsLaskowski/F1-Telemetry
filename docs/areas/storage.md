# Storage

## Scope

Where the server keeps its data: the three supported database providers, how one of them is chosen and reached
through environment variables, how the schema is created and kept current, and how a failing database access is
reported. Operators rely on it to connect the service to their database; every other area that stores or reads data
relies on the guarantees stated here (implemented in `F1Server.Db` and the three `F1Server.Db.*Migrations` projects).

## Behavior

### Choosing the database provider

- The provider is chosen at runtime by `F1SERVER_DATABASE_TYPE`, not at build time; the same service build serves
  every provider.

  | Value | Provider |
  | ----- | -------- |
  | `1` | MariaDB / MySQL |
  | `2` | Microsoft SQL Server |
  | `3` | PostgreSQL |
  | `99` | In-memory database, reserved for the automated tests |

- When `F1SERVER_DATABASE_TYPE` is not set or blank, the provider is MariaDB / MySQL (`1`).
- The value `99` is accepted only inside the test run; a service that is started with it refuses to use a database
  (see *Limits and errors*).
- One service instance uses exactly one database for its whole run.

### Connection settings

- The service stores data only when both `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME` are set and not blank; without
  both it stores nothing. Exactly one of them set ends the service with exit code 1 and the message
  `Database configuration incomplete, the service stops: F1SERVER_DB_NAME is not set` (or `F1SERVER_DB_HOST`) on
  standard error.

  | Variable | Meaning | Default |
  | -------- | ------- | ------- |
  | `F1SERVER_DB_HOST` | Database server, see the provider-specific format below | — (required) |
  | `F1SERVER_DB_NAME` | Name of the database | — (required) |
  | `F1SERVER_DB_USER` | User name | `f1telemetry` |
  | `F1SERVER_DB_PASSWORD` | Password | empty |
  | `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` | Microsoft SQL Server only: trust the server's TLS certificate | `true` |

- Format of `F1SERVER_DB_HOST`:
  - MariaDB / MySQL and PostgreSQL: `host`, `host:port`, an IPv6 address without a port (`::1`) or an IPv6 address in
    brackets with or without `:port` (`[::1]:5432`). An IPv6 address takes a port only in brackets. A zone id is written
    plainly (`fe80::1%eth0`, not `%25eth0`). Without a port, or with a port that is not a number from 1 to 65535, the
    default port is used (`3306` for MariaDB / MySQL, `5432` for PostgreSQL). An empty host (`:5432`) gives
    `localhost`. Any other value with colons is split at its first colon.
  - Microsoft SQL Server: the value is used unchanged as the SQL Server data source, so it follows SQL Server's own
    syntax (`host`, `host,port`, `host\instance`).
- Microsoft SQL Server is reached with SQL Server authentication (user and password), never with integrated Windows
  authentication.
- `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` set to `false` (in any letter case) makes the service validate the SQL
  Server's TLS certificate. Any other value, or no value, makes it trust the certificate without validation.
- Every connection identifies itself to the database server with the application name `F1Server`.
- The database client retries transient connection errors during the migration; for PostgreSQL this includes a server that is not reachable yet (six retries, about a minute, before the service ends).
  MariaDB / MySQL reads the server version before the migration, without retry, so a MariaDB / MySQL server that is
  not reachable yet ends the service at once (see *Start-up failure*).
- At startup the service prints the database host, database name and user it found, and only whether a password is
  set; the password itself is never written to the console or a log.

### Schema and migrations

- Whenever the service uses a database, it brings the schema to the latest version automatically at startup, before it
  loads its reference data or stores anything. No manual schema step is needed, neither for a new installation nor
  after an update.
- A single migration statement may run for up to 5 minutes.
- The schema ships with the reference data the service needs to recognise what the game sends: tracks, drivers,
  teams and nationalities. Which of them the service extends at runtime is described in [Sessions](sessions.md).
- Each provider has its own migration history, because the SQL dialects differ. Every schema change is made for all
  three providers, so the tables and columns are the same whichever provider is used. The numbering of the histories
  differs between the providers (the MariaDB / MySQL history started earlier), so a migration name identifies a
  change only within one provider.

### Timestamps

- Every timestamp the service stores (for example the creation time of a session or the last use of a game version) is
  in UTC.

### Start-up failure

- An invalid `F1SERVER_DATABASE_TYPE`, an unreadable MariaDB / MySQL server version, an unreachable server, a failed
  migration or a failed load of the reference data writes `Database start-up failed, the service stops:` and the
  error text to standard error and ends the service with exit code 1, after the configured OpenTelemetry output is
  flushed. The telemetry ports are not opened.
- The service does not retry itself; a container restart policy starts it again.

### Reporting database errors

- A write (insert, update or delete) never fails with an exception to its caller; it reports success or failure.
  A failure is logged and counted in the database error metric ([Observability](observability.md)); callers act only
  on the reported success or failure, not on the error text.
- Updating or deleting a record that does not exist is not an error: the write reports success and changes nothing.
- A read does not catch database errors: a failing query reaches its caller as an error. How a REST endpoint turns
  such an error into a response is stated per endpoint in the owning area (for session data in
  [Sessions](sessions.md)).
- Whether the startup migration has completed is the database state the health endpoints report
  ([Web API](web-api.md)).

## Limits and errors

- An `F1SERVER_DATABASE_TYPE` value other than `1`, `2`, `3` or `99` is not replaced by the default: the service
  ends with an error naming the value that was found.
- `F1SERVER_DATABASE_TYPE=99` outside the automated tests ends the service with an error stating that
  the in-memory database can only be used in unit tests.
- A failure to reach the database server is counted in the database error metric.
- A start-up failure of the configured database ends the service with exit code 1 (see *Start-up failure*).

## Related decisions

- [0001: Storage start-up problems end the service](../decisions/0001-storage-start-up-problems-end-the-service.md)

## Not here

- Which data is stored per session, how long it is kept and how it is deleted: [Sessions](sessions.md).
- Storage of learned track outlines: [Track shapes](track-shapes.md).
- Championship data: [Championships and statistics](championships-statistics.md).
- The database error metric and tracing of database commands: [Observability](observability.md).
- The health endpoints and the `F1SERVER_WEB` switch: [Web API](web-api.md).
- Running the service and a database with Docker, and the image's preset variables: [Deployment](deployment.md) and
  [`README.md`](../../README.md).
- Why the persistence layer is built the way it is: [`ARCHITECTURE.md`](../ARCHITECTURE.md).
