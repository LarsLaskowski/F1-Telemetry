# Areas

What the software does, area by area. Each area has one document here that states the behavior a user, an
operator or another component can rely on — formats, limits, error behavior, guarantees. The
[decision records](../decisions/README.md) explain *why* individual choices were made; the area documents say
*what holds today*. `ARCHITECTURE.md` shows how the parts fit together and links the areas instead of repeating them.

## Rules

- **One document per area**, `docs/areas/<slug>.md`, created from [`_template.md`](_template.md) and listed in the
  index below. The squad keeps it in step with the code (the Lead plans the update, the Dev writes it against the code as
  built): a change in behavior updates the area document in the same pull request.
- **Normative and stable.** Write what must hold, not how one language or library does it: the test is whether
  the document would still be true if the component were rewritten in another language. No class, package or
  function names as a contract (mention them only as a pointer to where it is implemented).
- **One home per behavior.** A cross-cutting topic (security, offline behavior) lives in the area that owns it; the
  others link there.
- **Size.** One readable document per area: split one that grows past `AREA_MAX_WORDS` words
  (`.squad/tools/squad_settings.py`; `decision-check.py` warns and names the split) into narrower areas — a Lead
  decision like any new area (below) — and fold one that says only a few sentences into a neighbor. Development and
  release process are not areas (see `CONTRIBUTING.md`).
- **A new area is a Lead decision** made in the plan (`plan.md`, *Areas*), with its name and scope; the Dev writes
  the document and its index row with the plan's documentation updates.
- Every decision record names its area in its `Area:` field (`—` for a record about the process). Area documents are
  not frozen by a release; their history is Git.

## Index

<!-- project:begin area-index -->
| Area | Scope | Not here |
| ---- | ----- | -------- |
| [Telemetry ingestion](telemetry-ingestion.md) | The fixed UDP telemetry and TCP replay ports, which packets and game versions (2019–2026) are accepted and evaluated, session change detection and recordability, raw packet logging | What is stored ([Sessions](sessions.md)), live push ([Live session](live-session.md)), shapes ([Track shapes](track-shapes.md)) |
| [Storage](storage.md) | The three database providers and their variables, automatic migration at startup, data access error reporting, UTC timestamps | Which domain data is stored ([Sessions](sessions.md) and the other areas) |
| [Sessions](sessions.md) | What is stored per session (participants, laps, time table, fastest laps, final classification, car telemetry of every car on recordable laps), when a session is finished, deleting a session, the session endpoints | Recordability ([Telemetry ingestion](telemetry-ingestion.md)), shapes, championships |
| [Championships and statistics](championships-statistics.md) | Creating a championship, assigning sessions to it, server statistics, with their endpoints | Session data itself ([Sessions](sessions.md)) |
| [Track shapes](track-shapes.md) | The track list, learning outlines from Motion and LapData, storing one per track and game version, the shape endpoints | The live map ([Live session](live-session.md)) |
| [Live session](live-session.md) | The `/live` hub, live session polling and messages, live positions and their throttling, the client behavior of the live view | Learned shapes ([Track shapes](track-shapes.md)), general HTTP rules ([Web API](web-api.md)) |
| [Web API](web-api.md) | Cross-cutting HTTP rules: routes, CORS, accepted host names, Swagger, no authentication, verbs for mutating calls, health endpoints, the web API switch | The domain endpoints (their areas) |
| [Observability](observability.md) | OpenTelemetry traces, metrics and logs and when each is active, database command tracing, the InfluxDB export | Raw packet logging ([Telemetry ingestion](telemetry-ingestion.md)) |
| [Deployment](deployment.md) | The two Docker images, their ports and volumes, the web app configuration, the nginx proxy for `/api` and `/live`, Docker health checks, `TZ` | Database variables ([Storage](storage.md)), OTLP variables ([Observability](observability.md)), the release process (`CONTRIBUTING.md`) |
| [Web app](web-app.md) | Pages and navigation of the Angular app, historical sessions, championships, tracks and statistics pages, the demo build | The live view ([Live session](live-session.md)), API formats (domain areas) |
| [Desktop tools](desktop-tools.md) | `F1ReplayClient`, `F1PacketTester` and `F1SessionFolderRename`: what each reads, sends and changes | How the server accepts replay packets ([Telemetry ingestion](telemetry-ingestion.md)) |
<!-- project:end area-index -->
