# F1-Telemetry

F1-Telemetry is a service that receives UDP telemetry data from EA's F1 games
(F1 2019 and newer) and stores it in a relational database. A companion Angular
web interface visualizes the collected data. The service is built on .NET 11 and
ships as two Docker images:

| Image | Docker Hub | Purpose |
| --- | --- | --- |
| Telemetry service | [`networlddev/f1-telemetry`](https://hub.docker.com/r/networlddev/f1-telemetry) | Receives and processes telemetry packets, exposes the API |
| Web interface | [`networlddev/f1-telemetry-app`](https://hub.docker.com/r/networlddev/f1-telemetry-app) | Visualizes the stored data |

The live session view shows every car on the track map learned from the motion packets. Hovering a driver in the legend or in the timing table, or focusing a legend entry with the keyboard, highlights the car on the map.

![Live driver tracker on the live session page](docs/images/live-drivertracker.gif)

---

## Setup with Docker

You need Docker and a supported database (PostgreSQL, MariaDB/MySQL or Microsoft
SQL Server). Both images are published to Docker Hub, so no local build is
required.

### Ports

| Port | Protocol | Container | Description |
| --- | --- | --- | --- |
| `20777` | UDP | service | Telemetry port the F1 game sends packets to |
| `20778` | TCP | service | Replay port the `F1ReplayClient` sends recorded packets to |
| `80` | TCP | service | REST API and SignalR hub |
| `80` | TCP | web app | Web interface (served by nginx) |

Configure the F1 game to send UDP telemetry to the host running the service on
port `20777`.

Both ports are fixed and cannot be changed. The replay port has to be
published (and allowed by the firewall of the host) whenever the
`F1ReplayClient` runs on another machine than the service, otherwise the client
cannot deliver a single packet.

### docker-compose example

```yaml
services:
  f1-telemetry:
    image: networlddev/f1-telemetry:latest
    restart: unless-stopped
    ports:
      - "20777:20777/udp"   # telemetry from the game
      - "20778:20778"       # packets from the replay client
      - "4820:80"           # REST API / SignalR
    environment:
      F1SERVER_DATABASE_TYPE: 3            # 1 = MariaDB, 2 = MSSQL, 3 = PostgreSQL
      F1SERVER_DB_HOST: db
      F1SERVER_DB_NAME: f1telemetry
      F1SERVER_DB_USER: f1
      F1SERVER_DB_PASSWORD: change-me
      F1SERVER_WEB: "true"
      F1SERVER_RUN_TELEMETRY_LOGGING: "false"
      TZ: Europe/Berlin
    volumes:
      - f1-logs:/var/f1-telemetry
    depends_on:
      - db

  f1-telemetry-app:
    image: networlddev/f1-telemetry-app:latest
    restart: unless-stopped
    ports:
      - "8080:80"
    environment:
      F1SERVER_HOST: f1-telemetry     # host of the service, as seen from the web app container
      F1SERVER_PORT: "80"             # API port of the service, as seen from the web app container

  db:
    image: postgres:17-alpine
    restart: unless-stopped
    environment:
      POSTGRES_DB: f1telemetry
      POSTGRES_USER: f1
      POSTGRES_PASSWORD: change-me
    volumes:
      - f1-db:/var/lib/postgresql/data

volumes:
  f1-logs:
  f1-db:
```

The database schema is created and migrated automatically on startup. On a fresh stack the service may stop once while the database is still starting; `restart: unless-stopped` starts it again.

### Service configuration

| Variable | Description |
| --- | --- |
| `F1SERVER_DATABASE_TYPE` | Database provider: `1` (MariaDB/MySQL), `2` (MSSQL) or `3` (PostgreSQL). |
| `F1SERVER_DB_HOST` | Database host: `host`, `host:port`, `::1` or `[::1]:5432` for MariaDB/MySQL and PostgreSQL (the provider's default port without one; see [Storage](docs/areas/storage.md)), SQL Server data source syntax for MSSQL. |
| `F1SERVER_DB_NAME` | Database name. Required together with `F1SERVER_DB_HOST`. |
| `F1SERVER_DB_USER` | Database user. |
| `F1SERVER_DB_PASSWORD` | Database password. |
| `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` | MSSQL only. Set to `false` to validate the server's TLS certificate instead of trusting it unconditionally. Defaults to `true`. |
| `F1SERVER_WEB` | Set to `true` to enable the REST API used by the web interface (port `80`). Needs both `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME`. |
| `F1SERVER_ALLOWED_ORIGINS` | Optional, empty by default. Comma-separated origins (e.g. `https://f1.example.org`) whose web pages may call the API and `/live` cross-origin; needed whenever the browser calls the service under another origin than the web app's, for example with `F1SERVER_URL` set (see [Web API](docs/areas/web-api.md#cross-origin-access)). |
| `F1SERVER_ALLOWED_HOSTS` | Optional, recommended against DNS rebinding; empty by default, which accepts every host name. Comma-separated host names without scheme and port (e.g. `f1.example.org`). List the host name the browser sends its API calls to: the web app's name in the address bar or, when `F1SERVER_URL` is set, the host of that URL, unless a proxy in front replaces the host; also every name or IP address under which another client (a monitor, a script) calls the service (see [Web API](docs/areas/web-api.md#accepted-host-names)). |
| `F1SERVER_RUN_TELEMETRY_LOGGING` | Set to `true` to write raw packet logs. Only in the container image; requires a volume mounted at `/var/f1-telemetry`. |
| `F1SERVER_TELEMETRY_HOST` | URL of an InfluxDB server that receives the human players' lap, car telemetry and car status data (e.g. `http://influxdb:8086`); the export is only active when all four `F1SERVER_TELEMETRY_*` variables are set. |
| `F1SERVER_TELEMETRY_BUCKET` | InfluxDB bucket the telemetry points are written to. |
| `F1SERVER_TELEMETRY_ORGANIZATION` | InfluxDB organization that owns the bucket. |
| `F1SERVER_TELEMETRY_TOKEN` | InfluxDB API token with write access to the bucket. |
| `TZ` | Time zone of the container. The service stores and reports every timestamp in UTC, so `TZ` does not change them. |

A database that cannot be started, or only one of `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME`, stops the service with exit code 1 (see [Storage](docs/areas/storage.md)). So do telemetry ports that cannot be opened (see [Telemetry ingestion](docs/areas/telemetry-ingestion.md#limits-and-errors)).

### Web interface configuration

| Variable | Description |
| --- | --- |
| `F1SERVER_HOST` | Host name of the F1-Telemetry service, reachable from the web app container. |
| `F1SERVER_PORT` | API port of the service, reachable from the web app container (default `80`, as inside the same Docker network; or the published port such as `4820` when using the Docker host address). |
| `F1SERVER_URL` | Optional. Leave empty (recommended) so the browser calls `/api` and `/live` on the web app's own origin and nginx proxies them to the service. Only set it if the browser has to reach the service directly under a different, publicly reachable URL; if that is another origin than the web app's, list the web app's origin in `F1SERVER_ALLOWED_ORIGINS` of the service. |

Because the web app proxies `/api` and `/live` (including SignalR WebSockets), only the
web app container needs to be exposed, for example through a reverse proxy or a
Cloudflare Tunnel.

To address the service by its container or service name, both containers must be attached
to the same user-defined Docker network (Docker Compose creates one automatically). The
default `bridge` network does not resolve container names, and a network attached with
`docker network connect` is lost when the container is recreated, so configure it
persistently (`networks:` in Compose or `--network` with `docker run`). nginx resolves
`F1SERVER_HOST` at startup and does not start if the name cannot be resolved.

### Health checks

Both images define a Docker `HEALTHCHECK`. The service reports on
`GET /api/serverhealth`, the web app on `GET /api/health`.

---

## Technical overview

What the service and the web app do, area by area — formats, limits, defaults and
error behavior — is described in [`docs/areas/`](docs/areas/README.md); how the
parts fit together in [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

F1-Telemetry is a multi-project .NET 11 solution. Incoming UDP packets are
parsed against the F1 packet contracts, dispatched by analyzers/factories to
specialized processors, and persisted through repositories. Multi-database
support is provided by provider-specific EF Core migration projects
(`F1Server.Db.MsSqlMigrations`, `F1Server.Db.MySqlMigrations`,
`F1Server.Db.PostgreSqlMigrations`). The `F1Server.WebApi` project exposes the
REST controllers and SignalR hubs that feed the Angular frontend.

NuGet versions are managed centrally in `Directory.Packages.props`. A few
references deviate from the "latest stable, upstream" rule — the pre-release
OpenTelemetry instrumentation packages, the MySQL provider fork and the analyzer
beta. Those decisions are documented in
[`docs/dependency-decisions.md`](docs/dependency-decisions.md).

### OpenTelemetry integration

The complete behavior of every signal, and of the optional InfluxDB export, is
described in [`docs/areas/observability.md`](docs/areas/observability.md).

Observability is implemented in `F1Server.Observability` around
`ObservabilityConfiguration`, which wires up traces, metrics and logs against the
[OpenTelemetry](https://opentelemetry.io/) SDK. All signals are tagged with the
resource attributes `service.name = F1-Telemetry`, `service.version` (the release
version, `0.0.0` in local builds) and a
`service.instance.id` of either `Development` or `Production` (derived from
`ASPNETCORE_ENVIRONMENT`).

Observability is activated at startup only when `F1SERVER_OTLP_TARGET` is set to
`1` or `3` **and** at least one signal endpoint is configured with a valid value. Each signal
is then enabled independently, depending on whether its endpoint variable is set
to a valid value. Any other target value and any endpoint that is not an absolute
`http` or `https` URL is reported at startup: the target value leaves OpenTelemetry
off, an invalid endpoint leaves only its signal off.

#### Configuration

| Variable | Description |
| --- | --- |
| `F1SERVER_OTLP_TARGET` | Export target: `1` (console) or `3` (OpenTelemetry). The Docker image defaults to `3`. |
| `F1SERVER_OTLP_TRACES_URL` | OTLP endpoint for traces. |
| `F1SERVER_OTLP_METRICS_URL` | OTLP endpoint for metrics. |
| `F1SERVER_OTLP_LOGGING_URL` | OTLP endpoint for logs. |
| `F1SERVER_OTLP_URL` | Legacy fallback used for the traces endpoint when `F1SERVER_OTLP_TRACES_URL` is not set. |
| `F1SERVER_TRACE_DB_COMMANDS` | Set to `true` to additionally trace every SQL command through `CommandInterceptor`. Defaults to `false`, since EF Core commands are already traced once via the automatic EF Core instrumentation described below. |

All OTLP exporters use the **gRPC** protocol, so endpoints should point at an
OTLP/gRPC collector (typically port `4317`), as an absolute URL, for example
`http://otel-collector:4317`.

InfluxDB readiness (`F1SERVER_TELEMETRY_*`) is checked at startup and repeated every
10 seconds until InfluxDB answers ready, indefinitely if it never does.

#### Traces

Configured when `F1SERVER_OTLP_TRACES_URL` (or the legacy `F1SERVER_OTLP_URL`)
is set. Activity is captured from the sources `F1-Telemetry` and
`F1-Telemetry-WebAPI`, plus automatic **Entity Framework Core** instrumentation.
Traces are exported over OTLP/gRPC when `F1SERVER_OTLP_TARGET` is `3`
(OpenTelemetry) and written to the console when it is `1`.

#### Metrics

Configured when `F1SERVER_OTLP_METRICS_URL` is set and always exported over
OTLP/gRPC. Alongside runtime, process and event-counter instrumentation
(`Microsoft.Data.SqlClient.EventSource` and `Microsoft.EntityFrameworkCore`),
the application publishes its own meter `F1-Telemetry.Metrics`. All custom
instruments are prefixed with `f1telemetry.` and are seeded to zero on startup so
they are visible immediately. Key instruments include:

| Instrument | Type | Description |
| --- | --- | --- |
| `f1telemetry.packets_received` | Counter | Total packets received from the game. |
| `f1telemetry.packets_processed` | Counter | Total packets processed (tagged by `PacketType`). |
| `f1telemetry.packets_in_queue` | Gauge | Packets waiting to be processed. |
| `f1telemetry.packet_processing_time` | Histogram | Processing time per packet (ms). |
| `f1telemetry.processing_errors` | Counter | Packet processing errors. |
| `f1telemetry.db_errors` | Counter | Database errors. |
| `f1telemetry.packets_logged` | Counter | Packets written to the raw log. |
| `f1telemetry.<packet>_packets` | Counter | Per packet-type counters (e.g. `cartelemetry_packets`, `lapdata_packets`, `motion_packets`). |
| `f1telemetry.<packet>_packet_processing_time` | Gauge | Per packet-type processing time (ms). |

#### Logs

Configured when `F1SERVER_OTLP_LOGGING_URL` is set. A dedicated
`ILoggerFactory` exports structured logs over OTLP/gRPC (with formatted
messages, scopes and parsed state values) while also writing to the console.

---

## Project stats

[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=networlddev_f1-telemetry&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=networlddev_f1-telemetry)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=networlddev_f1-telemetry&metric=bugs)](https://sonarcloud.io/summary/new_code?id=networlddev_f1-telemetry)
[![Security Rating](https://sonarcloud.io/api/project_badges/measure?project=networlddev_f1-telemetry&metric=security_rating)](https://sonarcloud.io/summary/new_code?id=networlddev_f1-telemetry)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=networlddev_f1-telemetry&metric=vulnerabilities)](https://sonarcloud.io/summary/new_code?id=networlddev_f1-telemetry)
