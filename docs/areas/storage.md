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

- The service stores data only when both `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME` are set and not blank. Without
  them it still receives telemetry, but records nothing.

  | Variable | Meaning | Default |
  | -------- | ------- | ------- |
  | `F1SERVER_DB_HOST` | Database server, see the provider-specific format below | — (required) |
  | `F1SERVER_DB_NAME` | Name of the database | — (required) |
  | `F1SERVER_DB_USER` | User name | `f1telemetry` |
  | `F1SERVER_DB_PASSWORD` | Password | empty |
  | `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` | Microsoft SQL Server only: trust the server's TLS certificate | `true` |

- Format of `F1SERVER_DB_HOST`:
  - MariaDB / MySQL: `host` or `host:port`. Without a port, or with a port that is not a number, port `3306` is used.
  - PostgreSQL: `host:port`, for example `db:5432`. A port that is not a number is replaced by `5432`.
  - Microsoft SQL Server: the value is used unchanged as the SQL Server data source, so it follows SQL Server's own
    syntax (`host`, `host,port`, `host\instance`).
- Microsoft SQL Server is reached with SQL Server authentication (user and password), never with integrated Windows
  authentication.
- `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` set to `false` (in any letter case) makes the service validate the SQL
  Server's TLS certificate. Any other value, or no value, makes it trust the certificate without validation.
- Every connection identifies itself to the database server with the application name `F1Server`.
- Database operations are retried by the database client when a connection error is transient.
- At startup the service prints the database host, database name and user it found, and only whether a password is
  set; the password itself is never written to the console or a log.

### Schema and migrations

- Whenever the service uses a database, it brings the schema to the latest version automatically at startup, before it
  loads its reference data or stores anything. No manual schema step is needed, neither for a new installation nor
  after an update.
- The migration runs once per start of the service. A single migration statement may run for up to 5 minutes.
- The schema ships with the reference data the service needs to recognise what the game sends: tracks, drivers,
  teams and nationalities. Which of them the service extends at runtime is described in [Sessions](sessions.md).
- Each provider has its own migration history, because the SQL dialects differ. Every schema change is made for all
  three providers, so the tables and columns are the same whichever provider is used. The numbering of the histories
  differs between the providers (the MariaDB / MySQL history started earlier), so a migration name identifies a
  change only within one provider.

### Reporting database errors

- A write (insert, update or delete) never fails with an exception to its caller. It reports success or failure; a
  failure is logged, its error text is kept as the last error of that unit of work, and it is counted in the
  database error metric ([Observability](observability.md)). Starting the next write clears the last error.
- Updating or deleting a record that does not exist is not an error: the write reports success and changes nothing.
  "Nothing found" and "failed" are therefore always distinguishable for a write.
- A read does not catch database errors: a failing query reaches its caller as an error. How a REST endpoint turns
  such an error into a response is stated per endpoint in the owning area (for session data in
  [Sessions](sessions.md)).
- Every write is committed on its own. An operation that consists of several writes is not atomic: when a later write
  fails, the earlier ones stay committed.
- Whether the startup migration has completed is the database state the health endpoints report
  ([Web API](web-api.md)).

## Limits and errors

- An `F1SERVER_DATABASE_TYPE` value other than `1`, `2`, `3` or `99` is not replaced by the default. The database
  configuration fails with an error naming the value that was found, and every database access of that run fails.
- `F1SERVER_DATABASE_TYPE=99` outside the automated tests fails the same way, with an error stating that the in-memory
  database can only be used in unit tests.
- When the database server cannot be reached while the connection is configured, the failure is logged (when logging
  is configured) and counted in the database error metric.
- When the startup migration fails, the database counts as not initialized: the reference data is not loaded and the
  health endpoints report the service as unhealthy.

## Related decisions

None recorded yet.

## Not here

- Which data is stored per session, how long it is kept and how it is deleted: [Sessions](sessions.md).
- Storage of learned track outlines: [Track shapes](track-shapes.md).
- Championship data: [Championships and statistics](championships-statistics.md).
- The database error metric and tracing of database commands: [Observability](observability.md).
- The health endpoints and the `F1SERVER_WEB` switch: [Web API](web-api.md).
- Running the service and a database with Docker, and the image's preset variables: [Deployment](deployment.md) and
  [`README.md`](../../README.md).
- Why the persistence layer is built the way it is: [`ARCHITECTURE.md`](../ARCHITECTURE.md).
