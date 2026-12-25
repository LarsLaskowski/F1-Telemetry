# Observability

## Scope

What the service reports about itself: OpenTelemetry traces, metrics and logs sent to a collector over OTLP, the
export of the player's driving data to InfluxDB, when each of them is active, what they contain, and what the service
writes to its console. Operators running a collector, InfluxDB and dashboards (for example Grafana on Prometheus,
Tempo, Loki or InfluxDB) rely on it.

## Behavior

### Activation

- OpenTelemetry is switched on at startup when `F1SERVER_OTLP_TARGET` is `1` or `3` **and** at least one endpoint
  variable holds a valid endpoint. Without a valid endpoint the service prints `Observability not available!` and runs without
  any signal; it needs no collector to work.
- `F1SERVER_OTLP_TARGET` must be `1` or `3`. Any other set value (`0`, `2`, `-1`, `abc`, `3.0`) switches OpenTelemetry
  off and the service prints `Observability: F1SERVER_OTLP_TARGET must be 1 (console) or 3 (OpenTelemetry),
  OpenTelemetry stays off` to the error output; unset or blank switches it off without a line.
- The endpoint variables, one per signal:

  | Variable | Signal |
  | -------- | ------ |
  | `F1SERVER_OTLP_TRACES_URL` | traces |
  | `F1SERVER_OTLP_METRICS_URL` | metrics |
  | `F1SERVER_OTLP_LOGGING_URL` | logs |
  | `F1SERVER_OTLP_URL` | traces, used only when `F1SERVER_OTLP_TRACES_URL` is not set or empty |

- An endpoint must be an absolute `http` or `https` URL (for example `http://otel-collector:4317`); a value such as
  `otel-collector:4317`, `localhost`, `/otel` or `ftp://host:4317` is not one. The service then prints `Observability:
  <variable> is not an absolute http or https URL, <traces|metrics|logs> are not exported` to the error output, never
  the value, and that signal stays off while the others and the start are unaffected. A blank value counts as not set,
  without a line. `F1SERVER_OTLP_URL` is read only while `F1SERVER_OTLP_TRACES_URL` is not set; an invalid
  `F1SERVER_OTLP_TRACES_URL` does not fall back to it.
- Each signal is active exactly when its endpoint is set and valid; the signals are independent of each other.
- `F1SERVER_OTLP_TARGET` selects where traces go: `3` sends them over OTLP to the traces endpoint, `1` writes them to
  the console instead. Metrics and logs are always sent over OTLP to their endpoint, whatever the target. The service
  Docker image sets `F1SERVER_OTLP_TARGET` to `3`, so there an endpoint variable is all that is needed.
- At startup the service prints the target and the three endpoints, each without user name, password, query or fragment.
  An endpoint with an unescaped `@` after the host part (in path, query or fragment) shows `(not a valid URL)` instead,
  even when the export with it works.
- Settings are read once at startup; changing them needs a restart.

### Export

- Every OTLP export uses gRPC. An endpoint is the absolute URL of an OTLP/gRPC receiver, typically on port `4317`
  (for example `http://otel-collector:4317`).
- A collector that is unreachable does not stop the service: it keeps receiving and storing telemetry.
- Every signal carries the resource attributes `service.name` = `F1-Telemetry`, `service.version` = the release
  version of the service (`X.Y.Z` from the release tag, `0.0.0` for local builds), and `service.instance.id` =
  `Development` when `ASPNETCORE_ENVIRONMENT` is `Development` (case-insensitive), `Production` otherwise.

### Traces

- Spans come from the activity sources `F1-Telemetry` (packet processing, sessions, services) and
  `F1-Telemetry-WebAPI` (API-level work), plus one span per database command issued through the data access layer.
  Every span is recorded (no sampling).
- While the HTTP API runs (see [Web API](web-api.md)), every incoming HTTP request and every outgoing HTTP call is
  traced as well; requests whose path contains `swagger` or `_framework` (case-insensitive) are not traced. These
  spans add to the export of the spans above; no span is exported twice. With target `1` they are written to the
  console, with `3` sent over OTLP.
- `F1SERVER_TRACE_DB_COMMANDS` set to `true` (case-insensitive) adds, while traces are active, one more span per SQL
  command in the source `F1-Telemetry`, lasting as long as the command and carrying the SQL text in the attribute
  `db.command`. Any other value, or none, leaves it off; by default each command is already traced once (above).
- Every received packet gets a `ProcessCurrentPacket` span with the attributes `f1.packet_id`, `f1.session_id` and
  `f1.packet_type`; the span is marked as an error when the packet had no session id or could not be processed.
- Packet types the game sends several times per second — Car Telemetry, Motion, Motion Ex, Lap Data, Car Status,
  Session History and Tyre Sets — are the exception: their `ProcessCurrentPacket` span, and the span of their
  processing step, is only recorded when processing failed or took longer than 10 ms. Such a span starts when the
  processing started and carries `f1.process_time_ms` in addition.

### Metrics

- The service publishes its own meter `F1-Telemetry.Metrics`. All its instruments exist from startup with the value
  `0`, so they are exported before the first packet arrives:

  | Instrument | Type | Unit | Meaning |
  | ---------- | ---- | ---- | ------- |
  | `f1telemetry.packets_received` | counter | packets | packets received from the game or the replay client |
  | `f1telemetry.packets_processed` | counter | packets | packets processed, tagged `PacketType` |
  | `f1telemetry.packets_in_queue` | gauge | packets | packets waiting to be processed |
  | `f1telemetry.packet_processing_time` | histogram | ms | processing time per packet, tagged `PacketType` |
  | `f1telemetry.processing_errors` | counter | errors | rejected or failed packets; a rejected header is tagged `LastError` (its rejection code), an unconverted packet `PacketType`, a failed processor `PacketType` and `ErrorType` (the exception's type name) |
  | `f1telemetry.db_errors` | counter | errors | database errors |
  | `f1telemetry.packets_logged` | counter | packets | packets written to the raw packet log |
  | `f1telemetry.packet_logging_time` | histogram | ms | time to write a packet to the raw packet log |
  | `f1telemetry.<type>_packets` | counter | packets | processed packets of one packet type |
  | `f1telemetry.<type>_packet_processing_time` | gauge | ms | processing time of the last packet of one type |

- `<type>` is one of `event`, `session`, `participants`, `lapdata`, `carstatus`, `cartelemetry`, `cardamage`,
  `carsetup`, `motion`, `motionex`, `finalclassification`, `sessionhistory`, `tyresets` and `lappositions`.
- The two histograms use the bucket boundaries 0.001, 0.01, 0.5, 1, 5, 10, 15, 20, 35, 50, 75, 100 and 150 ms.
- Alongside its own meter the service exports .NET runtime and process metrics and the event counters of the SQL Server
  client and of Entity Framework Core; while the HTTP API runs, also the ASP.NET Core metrics (requests, routing,
  diagnostics, Kestrel) and those of outgoing HTTP calls. No metric
  is exported twice.

### Logs

- Log export is opt-in through `F1SERVER_OTLP_LOGGING_URL`: without it the service sends no log records.
- With the logs endpoint set, the service's log records (packet processing, database access, telemetry reception and
  the HTTP API) are sent over OTLP and written to the console as well. Records carry the formatted message, their
  scopes and their structured values; the minimum level is Information.

### InfluxDB export

- The service writes the driving data of the human players to InfluxDB when all four variables are set; if one of
  them is missing or empty, nothing is written and the service prints `Live telemetry not available!` at startup:

  | Variable | Meaning |
  | -------- | ------- |
  | `F1SERVER_TELEMETRY_HOST` | URL of the InfluxDB server (for example `http://influxdb:8086`) |
  | `F1SERVER_TELEMETRY_BUCKET` | bucket the points are written to |
  | `F1SERVER_TELEMETRY_ORGANIZATION` | InfluxDB organization of the bucket |
  | `F1SERVER_TELEMETRY_TOKEN` | API token with write access to the bucket |

- The export is independent of OpenTelemetry and of `F1SERVER_OTLP_TARGET`. At startup the service prints the host,
  bucket and organization; the token is only reported as available, never printed.
- The host line shows no user name, password, query or fragment of a URL: it shows scheme, host, non-default port and
  path, the path only up to its first escaped question mark (`%3F`). Of a value without a scheme, such as
  `influxdb:8086`, it shows only the host name or address. It shows `(not a valid URL)` when no host can be told apart
  from a credential, and for a value with an unescaped `@` after the host part (in path, query or fragment), even when
  the connection with it works. The connection uses the value as configured.
- Points are written for every car driven by a human player of a session the service records, one point per packet:

  | Measurement | Written for every | Tags | Fields |
  | ----------- | ----------------- | ---- | ------ |
  | `LapData` | Lap Data packet, until the session is finished | `lapNumber`, `session`, `type` | `carPosition`, `currentLapNumber`, `driverStatus`, `gridPosition`, `lapDistance`, `lapTime`, `lastLapTime`, `sector1Time`, `sector2Time`, `sector3Time` |
  | `SessionData` | Lap Data packet, until the session is finished | `session`, `type` | `airTemperature`, `trackTemperature`, `fastestLapTime`, `fastestSector1`, `fastestSector2`, `fastestSector3`, `personalFastestLapTime`, `personalFastestSector1`, `personalFastestSector2`, `personalFastestSector3` |
  | `CarTelemetry` | Car Telemetry packet | `lapNumber`, `session`, `type` | `speed`, `gear`, `engineRPM`, `engineTemperature`, `throttle`, `brake`, `brakeTemp*`, `tyreInnerTemp*`, `tyreSurfaceTemp*`, `tyrePressure*` |
  | `CarStatus` | Car Status packet | `lapNumber`, `session`, `type` | `ersDeployed`, `ersHarvestedMGUH`, `ersHarvestedMGUK`, `fuelLevel`, `fuelRemainingLaps`, `tyreCompound` |

- `session` is the game's session id, `type` the name of the session type (for example `Race`), `lapNumber` the car's
  current lap. The fields marked `*` exist once per wheel with the suffixes `FrontLeft`, `FrontRight`, `RearLeft` and
  `RearRight`. `driverStatus` and `tyreCompound` are strings (names), all other fields numbers.
- Points carry no timestamp of their own; InfluxDB stamps them when they arrive, at millisecond precision. They are
  sent in batches of up to 1000 points, a batch as soon as no more points are waiting.
- A batch that cannot be written is dropped; the service keeps receiving and storing telemetry either way.
- InfluxDB readiness is checked at startup and repeated every 10 seconds until InfluxDB answers ready, then not again;
  if InfluxDB never answers ready, the check repeats indefinitely. Until then nothing is written and
  `GET api/serverhealth` answers `400` ([Web API](web-api.md)); once InfluxDB answered ready, writing starts without a
  restart.

### Console output

- Independently of OpenTelemetry the service prints its startup report (version, database host and name, whether the
  HTTP API, observability and packet logging are active) to the console. Passwords and tokens are never printed, only
  whether they are set.
- From the first packet the game sends to the telemetry port on, the service prints statistics every 5 minutes: total
  packets, packets of the current and the last session, average processing time, packets waiting in both processing
  queues and, with raw packet logging on, the average time to log a packet. The output stops once the game has stopped
  sending and the queue is empty, and resumes with the game's next packet. Packets from the replay port alone do not
  start it.
- Failures while the HTTP API starts (the web host or the fastest lap cache) are written to the console, with or
  without OTLP logging.

## Limits and errors

- Export failures (OTLP or InfluxDB) are not reported through the API or the console; the service carries on.

## Related decisions

- [0002: Invalid observability settings skip the signal](../decisions/0002-invalid-observability-settings-skip-the-signal.md)
- [0003: The web host exports only its HTTP instrumentation](../decisions/0003-web-host-exports-only-its-http-instrumentation.md)

## Not here

- The raw packet log on disk (`F1SERVER_RUN_TELEMETRY_LOGGING`): [Telemetry ingestion](telemetry-ingestion.md).
- The health endpoints and their checks: [Web API](web-api.md).
- Setting the variables in Docker and the images' defaults besides `F1SERVER_OTLP_TARGET`: [Deployment](deployment.md).
- Why particular OpenTelemetry package versions are used: [`dependency-decisions.md`](../dependency-decisions.md).
