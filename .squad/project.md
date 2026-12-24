# Project

What the squad needs to know about this project that is not stack-specific. Read by the Lead, the Devil's
Advocate, Security and the Reviewer; the test doubles are in `docs/UNIT_TESTS.md` (*Test doubles*). Not
template-managed: `adopt-template` creates it once and never overwrites it. A product PR updates it when the change
makes an entry untrue (`.squad/routing.md`, *Scope of a product PR*).

Every entry points: it names files, types or endpoints and links the document that says more. Behavior, values,
limits and sequences are written once, in the area documents (`docs/areas/README.md`), and the reasons in the
decision records; a copy here goes stale with the next change. `config-check.py` warns about an entry of more than
`PROJECT_ENTRY_MAX_PROSE` prose words (code spans and links do not count) and about a change that adds more than
`PROJECT_MAX_GROWTH` words to this file (`.squad/tools/squad_settings.py`).

## Security areas

A change that touches one of these lists it under *Security areas touched* in its plan, so Security reviews the
plan (`.squad/routing.md`, *Tiers*, which also says when a change is tier `security`). One line per area: what is
protected, the concrete types, files or endpoints, and a link to the area document that states its rules
(`- Session tokens: issued in src/Auth/, checked by every /api route — [Sessions](../docs/areas/sessions.md)`); no
limits, patterns or sequences.

- Database credentials: `F1SERVER_DB_*` read in `F1Server/Program.cs` and `F1Server.Db/Entity/F1ServerDbContext.cs`,
  never logged; MSSQL certificate trust via `F1SERVER_DB_MSSQL_TRUST_SERVER_CERTIFICATE` —
  [README](../README.md#service-configuration)
- Anonymous Web API and `/live` hub: no authentication; mutating actions (`ChampionshipController` POST,
  `SessionsController` DELETE, `TracksController` DELETE (no CORS)) need the matching HTTP verb; CORS in `F1Server.WebApi/WebHosting.cs`,
  allowed origins and `POST` guard in `F1Server.WebApi/Core/CrossOriginSettings.cs` and `CrossOriginPostFilter.cs`,
  `/live` guard in `F1Server.WebApi/Core/CrossOriginHubMiddleware.cs`, accepted host names in `F1Server.WebApi/Core/AllowedHostSettings.cs` —
  [Web API & real-time updates](../docs/ARCHITECTURE.md#web-api--real-time-updates)
- Parsing of external input: UDP and replay TCP packets in `F1Server.Service/TelemetryClient.cs`, byte parsing in
  `F1Server.Core/PacketAnalyzer.cs` and `F1Server.Core/Packets/PacketToObject/` (`ReadOnlySpan<byte>` bounds, expected
  sizes per game year) — [Packet pipeline](../docs/ARCHITECTURE.md#packet-ingestion--processing-pipeline)
- File writes: raw packet logs of `F1Server.Telemetry` under `/var/f1-telemetry`; session folders renamed by
  `F1SessionFolderRename` and read by `F1ReplayClient` (`F1Server.Shared/FileFunctions.cs`) —
  [Desktop tools](../docs/ARCHITECTURE.md#desktop-tools-and-f1servershared)
- Outbound calls: OTLP exporters configured in `F1Server.Observability/ObservabilityConfiguration.cs` and
  `F1Server.WebApi/WebHosting.cs` (`F1SERVER_OTLP_*`, endpoints validated in
  `F1Server.Observability/ObservabilitySettings.cs`); InfluxDB readiness requests in
  `F1Server.Telemetry/TelemetryWriter.cs` — [Observability](../docs/ARCHITECTURE.md#observability)
- Web app container: `F1ServerApp/docker_entrypoint.sh` substitutes `F1SERVER_HOST`, `F1SERVER_PORT` and `F1SERVER_URL`
  into the nginx proxy config and `env.js` — [Deployment](../docs/ARCHITECTURE.md#deployment)
- Logging of external data: packet values and SQL commands (`F1SERVER_TRACE_DB_COMMANDS`, `CommandInterceptor`) in logs
  and traces — [Observability](../docs/ARCHITECTURE.md#observability)

## Guarantees

Deliberate behavior that must not change without the Product Manager. One line each: the guarantee in a few words,
a link to its decision record where it was a real choice, and a link to the area document that states it.

- Multi-database support: every schema change works on MSSQL, MySQL/MariaDB and PostgreSQL, with one migration per
  provider — [Data access](../docs/ARCHITECTURE.md#data-access)
- One parser path per game year: the binary layout of each supported game (2019–2026) stays readable after a newer
  year is added — [Packet pipeline](../docs/ARCHITECTURE.md#packet-ingestion--processing-pipeline),
  [Game version specifications](../docs/ARCHITECTURE.md#game-version-specifications)
- The `vX.Y.Z` tag is the only source of the version; nothing is bumped in the repository —
  [CI/CD & releases](../docs/ARCHITECTURE.md#cicd--releases)
- Live updates are broadcast over the `/live` SignalR hub to every client; the hub is no RPC endpoint —
  [Web API & real-time updates](../docs/ARCHITECTURE.md#web-api--real-time-updates)

## Integration surface

What the Reviewer checks when the diff introduces or changes a thing of this kind: every place that must
change with it.

**A new or changed configuration option** touches:
- the `F1SERVER_*` read in `F1Server/Program.cs` (database: `F1Server.Db/Entity/F1ServerDbContext.cs`,
  observability: `F1Server.Observability/ObservabilitySettings.cs`, cross-origin access:
  `F1Server.WebApi/Core/CrossOriginSettings.cs`, accepted host names: `F1Server.WebApi/Core/AllowedHostSettings.cs`)
- the `ENV` defaults of `Dockerfile` (web app: `F1ServerApp/docker_entrypoint.sh` and its templates)
- the configuration tables and the `docker-compose` example in `README.md`
- the test that pins the reading (`F1Server.Tests/ServerProgramTests.cs`, `TelemetryConfigurationTests.cs`,
  `Observability/ObservabilitySettingsTests.cs`, `WebApi/CrossOriginSettingsTests.cs`, `WebApi/AllowedHostSettingsTests.cs`)

**A new or changed service / processor** touches:
- its interface in `F1Server.Core` or `F1Server.Service`
- its registration (`F1Server/Program.cs`, `F1Server.WebApi/WebHosting.cs`) or the processor selection
  (`ProcessorFactory`)
- the test double in `F1Server.Tests` (*Test doubles* in `docs/UNIT_TESTS.md`)
- the component description in `docs/ARCHITECTURE.md`

**A new game year or packet layout** touches:
- the game-version dispatch of `F1Server.Core/PacketAnalyzer.cs` and of every `PacketTo*` transformer, with the
  expected sizes in `ConstData` and `PacketHeader.HeaderSize` (decides the supported versions)
- the data classes of the year in `F1Server.Core/Packets/Data/F1-20XX/` and `PacketDataHierarchyTests`
- the per-year test folder `F1Server.Tests/F1-20XX/` with recorded packets in `F1Server.Tests/SampleData/`
- the specification `docs/F1 20XX Telemetry.md` and *Game version specifications* in `docs/ARCHITECTURE.md`

**A schema change** touches:
- the entity and its configuration in `F1Server.Db/Entity/` and the repository
- one migration in each of `F1Server.Db.MsSqlMigrations`, `F1Server.Db.MySqlMigrations` and
  `F1Server.Db.PostgreSqlMigrations` (naming in `AGENTS.md`, *Project configuration*)
- the seed data in `F1Server.Db/Entity/Seed/` when master data changes

**A new or changed API endpoint, hub message or `Data`/`ViewData` contract** touches:
- the controller in `F1Server.WebApi/Controllers/` (thin, the HTTP verb matching the effect) or `LiveSessionHub`
- the `Data`/`ViewData` model in `F1Server.Data`
- the typed model and HTTP or SignalR service in `F1ServerApp/src` and its Vitest spec
- the demo data of `npm run build:demo` when the contract changes (`F1ServerApp/src/demo-data`)
