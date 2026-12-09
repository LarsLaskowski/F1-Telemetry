# Observability

## Scope

What the service reports about itself: OpenTelemetry traces, metrics and logs sent to a collector over OTLP, when each
of them is active, what they contain, and what the service writes to its console when no collector is configured.
Operators running a collector and dashboards (for example Grafana on Prometheus, Tempo or Loki) rely on it; the health
endpoint `api/serverhealth` checks that the configured signals are active.

## Behavior

### Activation

- Observability is switched on at startup only when `F1SERVER_OTLP_TARGET` is an integer **and** at least one endpoint
  variable is set. Otherwise the service prints `Observability not available!` and runs without any signal; it needs
  no collector to work.
- The endpoint variables, one per signal:

  | Variable | Signal |
  | -------- | ------ |
  | `F1SERVER_OTLP_TRACES_URL` | traces |
  | `F1SERVER_OTLP_METRICS_URL` | metrics |
  | `F1SERVER_OTLP_LOGGING_URL` | logs |
  | `F1SERVER_OTLP_URL` | traces, used only when `F1SERVER_OTLP_TRACES_URL` is not set or empty |

- Each signal is active exactly when its endpoint is set; the signals are independent of each other.
- `F1SERVER_OTLP_TARGET` selects where traces go: `3` sends them over OTLP to the traces endpoint, `1` writes them to
  the console instead. Metrics and logs are always sent over OTLP to their endpoint, whatever the target. The service
  Docker image sets `F1SERVER_OTLP_TARGET` to `3`, so there an endpoint variable is all that is needed.
- At startup the service prints the target, the three endpoints and, for each signal, `successfully!` when it was set
  up or `failed!` when not, which includes a signal without endpoint.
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
  traced as well; requests whose path contains `swagger` or `_framework` (case-insensitive) are not traced.
- `F1SERVER_TRACE_DB_COMMANDS` set to `true` (case-insensitive) adds one more span per SQL command, with the SQL text in
  the attribute `db.command`. Any other value, or none, leaves it off.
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
  | `f1telemetry.processing_errors` | counter | errors | rejected or failed packets, tagged `LastError` or `PacketType` |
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
  diagnostics, Kestrel) and those of outgoing HTTP calls.

### Logs

- With the logs endpoint set, the service's log records (packet processing, database access, telemetry reception and
  the HTTP API) are sent over OTLP and written to the console as well. Records carry the formatted message, their
  scopes and their structured values; the minimum level is Information.
- Without the logs endpoint, only the HTTP API writes log records, to the console; the log records of packet processing
  and database access are not written anywhere.

### Console output

- Independently of OpenTelemetry the service prints its startup report (version, database host and name, whether the
  HTTP API, observability and packet logging are active) to the console. Passwords and tokens are never printed, only
  whether they are set.
- From the first packet the game sends to the telemetry port on, the service prints statistics every 5 minutes: total
  packets, packets of the current and the last session, average processing time, packets waiting in both processing
  queues and, with raw packet logging on, the average time to log a packet. The output stops once the game has stopped
  sending and the queue is empty, and resumes with the game's next packet. Packets from the replay port alone do not
  start it.

## Limits and errors

- A non-integer `F1SERVER_OTLP_TARGET` switches observability off completely, whatever endpoints are set.
- A signal whose endpoint is not set does not fail `api/serverhealth` (see [Web API](web-api.md)).
- Export failures are not reported through the API or the console; the service carries on.

## Related decisions

None recorded yet.

## Not here

- The raw packet log on disk (`F1SERVER_RUN_TELEMETRY_LOGGING`): [Telemetry ingestion](telemetry-ingestion.md).
- The health endpoints and their checks: [Web API](web-api.md).
- Setting the variables in Docker and the images' defaults besides `F1SERVER_OTLP_TARGET`: [Deployment](deployment.md).
- Why particular OpenTelemetry package versions are used: [`dependency-decisions.md`](../dependency-decisions.md).
