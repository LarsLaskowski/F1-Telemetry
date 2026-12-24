# Architecture

<!-- project:begin architecture -->
This document describes how F1-Telemetry is put together and, where the reasoning
is recoverable from the code, comments or existing docs, *why* it looks the way it
does. It complements [`README.md`](../README.md) (setup and configuration),
[`CONTRIBUTING.md`](CONTRIBUTING.md) (workflow), [`UNIT_TESTS.md`](UNIT_TESTS.md)
(test conventions) and [`dependency-decisions.md`](dependency-decisions.md) (NuGet
package choices) rather than repeating them. What the system does and guarantees — formats,
limits, defaults, error behavior — is stated once per area in the
[area documents](areas/README.md); the sections below link them instead of repeating that
behavior.

Where a design decision is not explained anywhere in the repository, this document
says so explicitly instead of inventing a rationale (see
[Undocumented decisions](#undocumented-decisions) at the end). New decisions are
recorded as decision records in [`decisions/`](decisions/README.md).

---

## High-level shape

```mermaid
flowchart LR
    Game["EA F1 game<br>(UDP telemetry)"] -->|UDP 20777| Listener[TelemetryClient]
    Replay["F1ReplayClient<br>(recorded packets)"] -->|TCP 20778| Listener
    Listener --> Processor[PacketProcessor]
    Processor --> Analyzer[PacketAnalyzer]
    Analyzer --> ProcessorFactory[ProcessorFactory]
    ProcessorFactory --> Repo[RepositoryFactory]
    Repo --> DB[(MSSQL / MySQL / PostgreSQL)]
    WebApi[F1Server.WebApi] --> Repo
    WebApi -->|REST| App[F1ServerApp - Angular]
    WebApi -->|SignalR /live| App
```

Two runtime processes ship as two Docker images (see [Deployment](#deployment)):
the .NET service (UDP listener, packet processing, REST API, SignalR hub) and the
Angular web app (served as static files by nginx).

| Area | Covers |
| ---- | ------ |
| [Telemetry ingestion](areas/telemetry-ingestion.md) | Ports, accepted packets and game versions, session changes, raw packet logging |
| [Storage](areas/storage.md) | Database providers and their configuration, migrations, data access errors |
| [Sessions](areas/sessions.md) | What is stored per session and the session endpoints |
| [Championships and statistics](areas/championships-statistics.md) | Championships, statistics and their endpoints |
| [Track shapes](areas/track-shapes.md) | Learning, storing and serving track outlines |
| [Live session](areas/live-session.md) | The `/live` hub, live session data and live positions |
| [Web API](areas/web-api.md) | Cross-cutting HTTP rules, health endpoints |
| [Observability](areas/observability.md) | OpenTelemetry signals and the InfluxDB export |
| [Deployment](areas/deployment.md) | Docker images, web app configuration, nginx proxy |
| [Web app](areas/web-app.md) | Pages of the Angular app and the demo build |
| [Desktop tools](areas/desktop-tools.md) | Replay client, packet tester, session folder rename |

The solution file is `.slnx` rather than the legacy `.sln` format — this is simply
the current Visual Studio standard for solution files, not a migration artifact or
tooling workaround.

---

## Packet ingestion & processing pipeline

1. **`TelemetryClient`** (`F1Server.Service`) opens a `UdpClient` on the telemetry
   port and a `TcpListener` on the replay port and receives asynchronously. The
   ports, the accepted packets and the raw packet logging are described in
   [Telemetry ingestion](areas/telemetry-ingestion.md).
2. Every received packet goes to **`PacketProcessor.ProcessPacket`**
   (`F1Server.Service/Runtime/PacketProcessor.cs`), which ignores packets of an
   unsupported game version, tracks session and game version changes of the others
   ([decision 0007](decisions/0007-packets-of-unsupported-game-versions-are-ignored.md))
   and hands the raw bytes to `PacketAnalyzer.GetPacketData`.
3. **`PacketAnalyzer`** (`F1Server.Core/PacketAnalyzer.cs`) dispatches on
   `PacketHeader.PacketType` to one reusable `PacketToXBase`-derived transformer per
   packet kind (e.g. `PacketToSessionData`). The class doc explains why exactly one
   instance is kept per packet type rather than created per call: the transformers
   are stateful, so "every concurrent processing path needs its own instance" — in
   practice this means a `PacketAnalyzer` is not meant to be shared across
   concurrently-processed sessions.
4. Inside each transformer, a **second dispatch happens by game version**. For
   example `PacketToSessionData.ExtractSessionDataPacket` switches on
   `GameVersion` from 2019 through 2026 and calls a separate `GetSessionData20XX`
   method per year, each reading a different expected payload size
   (`ConstData.F12019SessionSize` … `F12026SessionSize`). The same pattern repeats
   for every packet type. This is the concrete reason the codebase (and
   `F1Server.Tests`, with one folder per game year) is organized per game version:
   **EA changes the binary packet layout with most yearly game releases**, so a
   single generic parser cannot cover all supported games. Adding support for a new
   game year means adding it to the version dispatch and to the existing extraction
   path only where its layout differs — this is why the packet tests are split per
   game version as well (see [`UNIT_TESTS.md`](UNIT_TESTS.md)).
   The per-year data classes in `F1Server.Core/Packets/Data` do not repeat that
   split: a year whose layout only adds fields derives from the previous year (for
   example `LapData2023 : LapData2022`), and years whose layouts diverge share an
   abstract base class with the common properties (`LapDataBase`,
   `CarStatusDataBase`). In an inheritance chain, a year-type check means that
   year or a newer year derived from it, not an exact year match. Use `GameVersion`
   when the exact game year matters. `PacketDataHierarchyTests` pins the expected
   direct base types of the listed data classes.
   The extraction follows the same idea: the version dispatch still creates the data
   object of the exact game year, but years that only extend an earlier layout share
   one extraction method that fills this object (for example
   `PacketToLapData.ExtractSingleCarLapDataSince2021` for F1 2021–2026). Inside such a
   method, the fields a later year added are read behind a `GameVersion >= 20XX`
   check, and sections that several years share live in their own helper methods,
   which keep the `ref byte` signature of the packet buffer and allocate nothing.
5. The resulting typed object goes back through `PacketProcessor`, which asks
   **`ProcessorFactory.GetProcessor`** (`F1Server.Service/Processors/ProcessorFactory.cs`)
   for a `BaseProcessor` keyed by `PacketTypes` (Session, Participants, LapData,
   SessionHistory, CarStatus, CarTelemetry, FinalClassification,
   LapPositions, Motion; the Time Trial packet gets none, see [decision 0008](decisions/0008-time-trial-processor-removed.md)). Processors are cached **per session** and the cache is cleared
   whenever the session changes, because processor instances hold header
   information for the session they were created for and must not leak state
   across sessions.
6. The processor persists the object through **`RepositoryFactory`** (see below), except that a lap's car
   telemetry and a learned track shape are queued to the background database writer
   (`F1Server.Service/Runtime/DatabaseWriter.cs`) instead; what is stored per session is described in
   [Sessions](areas/sessions.md).

## Learned track shapes

EA publishes no track maps, and the telemetry carries no track outline either, so
the outline of every track is learned from the cars driving on it
(`F1Server.Service/Tracks`): `SessionProcessor` creates a `TrackShapeRecorder` for a
recorded session, `MotionProcessor` feeds it the paired Motion and LapData samples,
`TrackShapeBuilder` turns them into an outline; `MotionProcessor` builds it on the packet processing thread and
hands it to the background database writer (`F1Server.Service/Runtime/DatabaseWriter.cs`), whose job stores it
through `TrackShapeRepository`, so the insert no longer runs while a Motion packet is processed;
`TrackService` deletes a shape on request, so it is learned again by the next recorded session.
How a shape is learned, when it is stored and how it is served is described in
[Track shapes](areas/track-shapes.md).

- **Why the median of all cars:** the per-segment median is robust against spins
  and different racing lines, and pairing Motion and LapData by frame instead of
  taking the latest lap distance keeps low packet rates usable.
- **Why two completed laps:** a shape is stored only after two laps were completed and
  at least 90 % of the segments have a position, so one lap of one car cannot fix a poor outline
  ([0021](decisions/0021-track-shapes-are-stored-on-two-completed-laps.md)); a stored
  shape that is still poor can be deleted and learned again
  ([0022](decisions/0022-a-learned-track-shape-can-be-deleted.md)).
- **Why per track and game version:** the world coordinates of a track can change
  between game releases, so a shape learned in one game is not reused for another.

## Live positions

The driver tracker shows every car of the live session on the learned outline.
**`MotionProcessor`** turns the Motion packets of a valid session into an immutable
**`LivePositionsData`** snapshot (`LivePositionsBuilder`); the hosted
**`LivePositionsBroadcaster`** (`F1Server.WebApi/Core`) sends it to each subscribed
connection separately, and **`TrackMapComponent`** draws it in the web app. The snapshot content,
the rates, the subscriptions and the client behavior are described in
[Live session](areas/live-session.md).

- **Why throttled by session time:** the game sends up to 60 Motion packets per
  second. Throttling by session time instead of the wall clock keeps it
  deterministic for replays and tests, stops updates while the game is paused,
  and publishes immediately after a flashback, when the session time jumps back.
- **Why the processing thread never waits:** it only replaces the snapshot
  reference in `F1ServerApplicationData.LivePositions`; sending is done by the
  broadcaster and, on subscribe, by the hub for the calling client, so a slow client
  never delays packet processing.
- **Why the snapshot is sent on subscribe:** the broadcaster sends a snapshot only
  once, and none is created while the session time stands still, so a client joining
  during a pause would draw nothing
  ([decision 0023](decisions/0023-a-subscribing-client-receives-the-current-snapshot.md)).
- **Why a clear is sent as `null`:** a client keeps the last snapshot otherwise, so
  the cleared snapshot is sent once as `null`
  ([decision 0005](decisions/0005-cleared-live-positions-are-sent-as-null.md)).
- **Why per connection:** a group send stays pending while one member does not
  drain, which delayed every viewer, so each subscribed connection gets its own send
  and a connection whose previous send is pending skips snapshots
  ([decision 0024](decisions/0024-live-positions-are-sent-per-connection.md)).
- **Why a subscription:** ten updates per second with 20+ cars are wasted
  bandwidth for pages without the tracker.
- **Map orientation:** the SVG uses the world X/Z coordinates unchanged.
  Inverting Z (the usual "Y up" conversion) mirrors the tracks, which was
  verified against the known direction of travel of the recorded tracks
  (Silverstone, Austria, Shanghai and Melbourne clockwise, Jeddah
  counter-clockwise). The game world has no north, so a track may appear
  rotated compared to official maps.

## Game version specifications

- Every supported game year has a corresponding specification document under
  `docs/` — e.g. `docs/F1 2025 Telemetry.md` for the 2025 game — converted from
  EA's official UDP telemetry release for that year (the original PDF/DOCX/TXT is
  kept alongside it under [`docs/original-specs/`](original-specs)). These
  documents are the authoritative source for packet layouts, field types, and
  appendix reference data (driver, team, track, nationality IDs) for that year,
  and are what the per-year extraction paths described above (point 4) are
  implemented against.
- **A new game version must not be implemented before its specification document
  exists under `docs/`.** Adding support for a new EA release means: obtain and
  add the official specification (`F1 20XX Telemetry.md`, plus the original
  PDF/DOCX/TXT under `docs/original-specs/`) first, then implement the per-year
  extraction paths, entities, migrations, and tests against it — never the other
  way around. This keeps every packet-layout change traceable to a written,
  checked-in source instead of being reverse-engineered from captured packets or
  guesswork.
- Implementation plans for a new game version (see e.g.
  [`docs/concepts/integrate_f1_2026.md`](concepts/integrate_f1_2026.md)) should
  reference specific sections of that year's specification document for every
  field-level or size change they describe.

## Data access

- **`RepositoryFactory`** (`F1Server.Db/Entity/RepositoryFactory.cs`) wraps a
  pooled `PooledDbContextFactory<F1ServerDbContext>` and hands out repository
  instances through compiled constructor delegates cached per type, avoiding
  reflection on every call. The standard usage pattern everywhere in the codebase
  is:

  ```csharp
  using (var dbFactory = RepositoryFactory.CreateInstance())
  {
      var sessionRepository = dbFactory.GetRepository<SessionRepository>();
  }
  ```

- **`RepositoryBase<TQueryable, TEntity>`** exposes `GetQuery()` returning
  `AsNoTracking()` queries, plus a shared `LastError` property that the write
  methods set and that feeds the database error metric. How data access reports
  errors is described in [Storage](areas/storage.md).
- **Provider selection is runtime configuration, not a build-time choice.**
  `F1ServerDbContext.DetectServerType()` reads `F1SERVER_DATABASE_TYPE` (values
  and defaults in [Storage](areas/storage.md)). One Docker image therefore serves
  all three supported databases — the provider is picked by an environment
  variable, not by shipping separate images per database.
- **Migrations are split into three projects** (`F1Server.Db.MsSqlMigrations`,
  `F1Server.Db.MySqlMigrations`, `F1Server.Db.PostgreSqlMigrations`) instead of
  one. The repository does not state the reason explicitly, but it follows
  directly from how EF Core migrations work: each provider needs its own model
  snapshot and its own migration history, since column types, precision and
  provider-specific SQL differ per engine. A single shared migration history
  cannot target three different SQL dialects, so the split is a consequence of
  supporting three databases from one codebase rather than an arbitrary
  organizational choice. Because of this, schema changes must be applied to all
  three provider projects to keep them in sync (see the migration workflow in
  [`AGENTS.md`](../AGENTS.md)); the automatic migration at startup is described in
  [Storage](areas/storage.md). A database start-up failure ends the service
  ([decision 0001](decisions/0001-storage-start-up-problems-end-the-service.md)).

## Web API & real-time updates

- **`WebHosting.cs`** (`F1Server.WebApi`) is the composition root: it registers
  the business services (`ChampionshipService`, `CarTelemetryService`, etc.) so
  that "the controllers stay limited to the transport concerns", wires up
  Swagger (Development only), the caches, CORS, and maps the SignalR hub. The
  service serves no web app files; the web app has its own image. The HTTP rules
  every endpoint follows are described in [Web API](areas/web-api.md).
- **`HybridCache`** is registered (with a 5-minute default expiration) because it
  combines a local L1 cache with an optional distributed L2 cache behind the same
  API, so a distributed cache could be added later without changing call sites.
  The session list uses it as one entry that carries the change counter it was
  loaded under ([decision 0004](decisions/0004-session-list-cache-keyed-by-a-change-counter.md)).
- **Controllers stay thin** by design: business logic lives in services/processors,
  controllers only translate HTTP requests into service calls.
- **`LiveSessionHub`** (`/live`) is a broadcast channel, not an RPC endpoint: its
  only methods register and unregister the connection for the live positions (registering also sends the
  current snapshot to the caller; the methods return nothing), and all other messages are
  sent by `LiveSessionController` through its `TimerManager` polling. Methods,
  messages and their timing are described in [Live session](areas/live-session.md).
- **No authentication or authorization is implemented.** Every controller action
  and the `/live` hub are anonymously reachable; this is a documented, deliberate
  fact (see [`AGENTS.md`](../AGENTS.md)), not an oversight to silently work
  around. Do not describe cookie- or OAuth-based authentication as configured —
  it isn't. Because of this, mutating endpoints must use the matching HTTP verb
  (`POST`/`PUT`/`DELETE`, never `GET`) so state-changing calls cannot be triggered
  by a plain link, an `<img>` tag, or another cross-site request — that verb
  discipline is the actual safety net in the absence of auth.
  It is complemented by a CORS [allow-list](areas/web-api.md#cross-origin-access) that is empty by default (plus the
  local origins in Development), by a guard that refuses a controller `POST` of an unlisted origin without a JSON
  content type ([0030](decisions/0030-cross-origin-access-is-an-allow-list.md)) and by one that refuses a `/live` hub
  request of an unlisted origin without a connection token
  ([0031](decisions/0031-web-pages-need-a-connection-token-for-live.md)). An opt-in
  [host check](areas/web-api.md#accepted-host-names) against DNS rebinding refuses requests for unlisted host names
  once `F1SERVER_ALLOWED_HOSTS` is set ([0032](decisions/0032-accepted-host-names-are-an-opt-in-list.md)).
- **Why there is no auth layer at all:** F1-Telemetry is built for private,
  local-network use — a single user or a small group on a trusted LAN running
  their own instance, not a multi-tenant service exposed to the internet. Given
  that scope, adding a login/authorization layer was deliberately left out
  rather than deferred as unfinished work. A direct consequence is that
  mutating actions such as creating championships or deleting sessions are
  reachable by anyone who can reach the API, with no further access control —
  this is accepted as fine for the intended deployment (a private network),
  not a gap to close. Treat any future request to add auth as a scope change
  that needs an explicit decision, not a bug fix.

## Observability

- **`F1Server.Observability`** builds three independent OpenTelemetry pipelines —
  tracing, metrics and logging — each configured separately in
  `ObservabilityConfiguration`.
- Activation is **conditional and per-signal**: each signal is enabled
  independently by its own valid endpoint variable, and the service runs normally
  without any of them. The application therefore does not require an
  OpenTelemetry collector to function — observability is opt-in infrastructure
  layered on top of a service that works without it, which matters for anyone
  running the Docker image standalone. An invalid setting skips its signal with a
  report instead of stopping the service
  ([0002](decisions/0002-invalid-observability-settings-skip-the-signal.md)).
- The web host adds tracer and meter providers for its HTTP instrumentation
  only; the service's sources and meter are exported by `F1Server.Observability`,
  so nothing is exported twice
  ([0003](decisions/0003-web-host-exports-only-its-http-instrumentation.md)).
  The variables, exporters and the optional InfluxDB export are described in
  [Observability](areas/observability.md).

## Desktop tools and F1Server.Shared

- **`F1Server.Shared`** is referenced only by `F1ReplayClient` and
  `F1SessionFolderRename` (and by `F1Server.Tests`, to test that shared code) —
  never by the server projects (`F1Server`, `F1Server.Service`,
  `F1Server.WebApi`, …). It holds session-file detection and filesystem helpers
  that are only relevant to local desktop tooling working with recorded packet
  captures on disk; the live UDP/DB pipeline has no use for them, which is why
  the boundary is kept strict rather than folding this into a shared core
  library.
- **`F1ReplayClient`** (WPF) replays recorded packet files to the service's
  replay port, so a session can be re-processed without a live game running;
  **`F1PacketTester`** (console) checks recorded packet files for a few known
  anomalies; **`F1SessionFolderRename`** (console) renames the session folders of
  logged packet captures. What each tool reads, sends and changes is described in
  [Desktop tools](areas/desktop-tools.md).

## Frontend architecture

- **`F1ServerApp`** uses standalone components throughout: `main.ts` calls
  `bootstrapApplication(AppComponent, …)` with `provideRouter` and lazy
  `loadComponent` routes (no root `NgModule`). The routes live in
  `src/app/app.module.ts`, which only exports the `routes` array despite its
  name. Each component imports the specific Angular Material symbols it needs in
  its own `imports` array; there is no shared Material module. New code should
  follow the pattern the surrounding files already use.
- **Change detection is zone-based, not zoneless.** `main.ts` calls
  `provideZoneChangeDetection()`. Consistent with that, components that receive
  data from the SignalR service (e.g. `LiveSessionComponent`) inject
  `ChangeDetectorRef` and call `markForCheck()` after data arrives, because
  SignalR callbacks run outside Angular's normal change-detection triggers.
  When adding new live-data consumers, follow the same pattern: data received
  asynchronously outside a template-bound event needs an explicit
  `markForCheck()` call or it will not render until something else triggers
  change detection. Components that keep their state in Angular signals (e.g.
  `TrackMapComponent`) need no `markForCheck()`, because setting a signal that
  the template reads schedules change detection by itself.
- **Backend communication** is REST via `HttpClient` for request/response data
  plus a dedicated `SignalrService` wrapping `@microsoft/signalr`'s
  `HubConnectionBuilder` (with automatic reconnect and a retried initial start) for the live `/live` hub
  feed. Reuse `SignalrService` for any new live-update feature instead of
  opening a second hub connection. The pages are described in
  [Web app](areas/web-app.md).
- **Static demo without a server.** The build configuration `demo` replaces
  `environment.ts` and `src/app/demo/demo-providers.ts` (empty in every other
  build, so no demo code ships in the Docker image) and adds two providers:
  `DemoApiInterceptor` answers the API requests from the JSON files in
  `demo-data/api`, and `DemoSignalrService` overrides
  `SignalrService.createConnection` with a `DemoHubConnection` that replays the
  recorded live session; what the demo answers is described in
  [Web app](areas/web-app.md). **Why this way:** the components call `HttpClient` and
  `SignalrService` directly, so swapping both at the DI level keeps every
  component unchanged and the demo cannot drift from the real data flow. The
  data in `F1ServerApp/src/demo-data` is real server output, recorded and
  exported - and anonymized - by `F1ServerApp/demo/export-demo-data.mjs`,
  because synthetic data cannot produce learned track shapes or plausible live
  positions. The script fails instead of writing unchecked or incomplete data
  ([decision 0025](decisions/0025-the-demo-data-script-fails-closed.md),
  [Web app](areas/web-app.md#demo-build)). Asset URLs must stay relative to the base href (`assets/...`), since
  the demo is served below a sub-path.

## Deployment

- The service and the web app ship as **two separate Docker images**, each
  built from its own multi-stage Dockerfile (`Dockerfile` at the repo root, and
  `F1ServerApp/Dockerfile`):
  - Service: `dotnet/sdk:11.0-alpine` build → publish → `dotnet/aspnet:11.0-alpine`
    runtime.
  - Web app: `node:26-alpine` build (`npm ci && npm run build`) → `nginx:1-alpine`
    runtime serving the compiled Angular bundle.

  Ports, variables, the nginx proxy and the health checks of both images are
  described in [Deployment](areas/deployment.md).
- **Why two images instead of one:** the web app is built as a static SPA (a
  compiled Angular bundle with no server-side rendering), so it has no
  dependency on .NET at runtime — it only needs a static file server. Shipping
  it inside the .NET runtime image would add an unused ASP.NET Core runtime to
  the web app's footprint and an unused Node/Angular build output to the
  service's; nginx serving the compiled bundle is the natural fit instead, and
  the two images can be deployed, scaled, or restarted independently.

## CI/CD & releases

- **CI (`.github/workflows/ci.yml`)** runs on every push to `main` and on every pull
  request, as four independent jobs:
  - `build-test` restores, builds and tests only the backend entry points
    (`F1Server/F1Server.csproj`, `F1Server.Tests/F1Server.Tests.csproj`) rather than
    the whole `.slnx`, the same restricted project set the Dockerfile and CodeQL
    build; local builds use the solution-wide commands of
    [`.squad/stack.md`](../.squad/stack.md), which restore and compile
    `F1ReplayClient` on Linux too (`EnableWindowsTargeting`). This is the job that gates the PR.
  - `sonar-analyze` repeats the same restricted restore/build/test cycle — the
    SonarQube scanner instruments the MSBuild compilation itself, so analysis output
    only exists for a build run between its `begin` and `end` steps in the same
    job — this time with `--collect:"XPlat Code Coverage"` (OpenCover format)
    feeding a SonarQube Cloud analysis (project `networlddev_f1-telemetry`). It is
    a separate job from `build-test` specifically so a SonarQube-side failure (an
    outage, an expired token, a quota limit) never fails the check that gates
    merging into `main` or, downstream, cutting a release — only `build-test`'s
    result does. A first step checks whether `SONAR_TOKEN` is set and publishes the
    result as a step output; every other SonarQube step, and the restore/build/test
    steps that feed it, are skipped when it is empty — which is always true for
    Dependabot-triggered and fork-PR runs, since GitHub does not expose repository
    secrets to them; `build-test` still runs and still gates the PR in that case.
    The token is in the environment of that check step and of the scanner's `begin`
    and `end` steps only, no longer of the restore, build and test steps (this narrows
    the exposure, it does not isolate the token from code those steps run). The scanner
    is the version pinned in `.config/dotnet-tools.json`, installed with
    `dotnet tool restore`.
  - `build-frontend` builds `F1ServerApp` with `npm ci --ignore-scripts`
    across a Node.js version matrix (`24`, `26`) and runs the frontend tests with
    `npm test -- --watch=false` (Vitest in jsdom); it also runs `npm run build:demo`, so
    a change that breaks only the demo configuration fails the pull request. The demo workflow uses the same
    npm install flags; the frontend Docker image build uses plain `npm ci`.
  - `decision-records` runs `.squad/tools/decision-check.py --require-history
    --tags-fetched` on the full history, so a decision record that a release tag
    contains can only change its status.
- **Every workflow** sets its token permissions explicitly (`permissions: {}` at workflow
  level where its jobs differ, each job only what it needs), every checkout drops its
  credentials (`persist-credentials: false`), every job has a `timeout-minutes`, and every
  action is pinned to a full commit SHA with a version comment.
- **CodeQL (`.github/workflows/codeql.yml`)** runs a C#-only security analysis on
  push to `main`, on every pull request, and on a weekly schedule (Mondays,
  04:00 UTC), building the same restricted `F1Server/F1Server.csproj` project set as
  CI.
- **Release (`.github/workflows/release.yml`)** triggers only on pushing a tag
  matching `v*.*.*` and runs three jobs in order, each with only the permissions it needs
  ([decision record 0026](decisions/0026-releases-publish-from-least-privilege-jobs.md)):
  - `test` (read-only token) checks that the tagged commit is contained in `main` — if it
    is not, the workflow fails and no image is pushed (the GitHub Release the maintainer
    published stays) — and then rebuilds and retests the backend, intentionally without
    any SonarQube step, so a release can never fail or be blocked by SonarQube status;
    that only runs in CI's `sonar-analyze` job, on `main` pushes and pull requests.
  - `images` (read-only token, environment `release`, which holds the Docker Hub secrets)
    builds and pushes the two [Deployment](#deployment) Docker images independently —
    server (`networlddev/f1-telemetry`) and web app (`networlddev/f1-telemetry-app`) —
    each tagged with both the version derived from the tag (`v1.2.3` → `1.2.3`) and
    `latest`, with provenance (`mode=max`) and SBOM attestations. The job pins each
    image's base layer by resolving `mcr.microsoft.com/dotnet/aspnet:11.0-alpine` and
    `nginx:1-alpine` to their current digest and passing it in as a `BASE_*_DIGEST`
    build arg, so a release records the exact base image it was built against rather
    than floating on a mutable tag.
  - `github-release` (the only job with `contents: write`, no checkout) creates or
    updates the GitHub Release for the tag with auto-generated release notes plus a short
    list of the two published image references.
- **Demo (`.github/workflows/demo.yml`)** also triggers on `v*.*.*` tags (and
  manually). It builds the web app with `npm run build:demo` - with the tag's
  version, like the web app image - and deploys it to GitHub Pages. Without demo
  data in `F1ServerApp/src/demo-data` the deployment is skipped instead of
  publishing an empty demo.
- **The `vX.Y.Z` git tag is the single source of truth for the version.** Nothing has
  to be bumped in the repository before a release; the release workflow passes the
  version derived from the tag as a `VERSION` build arg to both Docker builds:
  1. The server `Dockerfile` builds and publishes with `-p:Version=$VERSION`, so the
     SDK-generated `AssemblyVersion`, `FileVersion` and `InformationalVersion` of
     every backend assembly carry the release version. `ServiceInformation` in
     `F1Server.Observability` reads the informational version and provides it for
     the startup output and as OpenTelemetry `service.version`.
  2. The web app `Dockerfile` runs `npm version $VERSION --no-git-tag-version`
     before `npm run build`, inside the image only. The Angular `FooterComponent`
     imports `version` from `package.json`, so the footer shows the release version.

  The repository itself only holds the placeholder `0.0.0` — `Version` in
  [`Directory.Build.props`](../Directory.Build.props) and `version` in
  `F1ServerApp/package.json`/`package-lock.json`. Local builds, CI builds and
  `ng serve` report that placeholder on purpose: only released images need a real
  version, and a placeholder cannot go stale the way a hand-bumped release number
  did. The remaining assembly metadata (product, description, company, copyright)
  is also set centrally in `Directory.Build.props` and generated by the SDK.

---

## Undocumented decisions

A decision a change introduces is recorded as a decision record in
[`decisions/`](decisions/README.md). A gap found in an older decision whose reason is
not stated anywhere is listed here instead of being left for the next person.
<!-- project:end architecture -->

## Development process

This repository is developed with Claude Code: `AGENTS.md` holds the rules every AI coding agent reads, the
skills live under `.claude/skills/` and the squad roles under `.claude/agents/`. Every pull request is reviewed
before it is opened by the read-only reviewer in `.claude/agents/squad-reviewer.md`. The squad skills
(`squad-issue`, `squad-spec`) wrap that review in the bounded pipeline of [`.squad/routing.md`](../.squad/routing.md):
a Lead plans, picks the tier that decides how much of the pipeline runs and owns every decision, tests come
first, the gates run before the review, and every loop limit ends in a Lead decision — only one the Lead cannot
make reaches the human. The stack's commands live in [`.squad/stack.md`](../.squad/stack.md), the project's
guarantees and attack surface in [`.squad/project.md`](../.squad/project.md).

The reasoning behind individual choices is recorded as decision records in [`docs/decisions/`](decisions/README.md),
not here; this document describes how the system works and links a record where a guarantee or flow results
from one.
