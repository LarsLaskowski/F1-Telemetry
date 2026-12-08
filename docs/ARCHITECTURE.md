# Architecture

<!-- project:begin architecture -->
This document describes how F1-Telemetry is put together and, where the reasoning
is recoverable from the code, comments or existing docs, *why* it looks the way it
does. It complements [`README.md`](../README.md) (setup and configuration),
[`CONTRIBUTING.md`](CONTRIBUTING.md) (workflow), [`UNIT_TESTS.md`](UNIT_TESTS.md)
(test conventions) and [`dependency-decisions.md`](dependency-decisions.md) (NuGet
package choices) rather than repeating them.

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

The solution file is `.slnx` rather than the legacy `.sln` format — this is simply
the current Visual Studio standard for solution files, not a migration artifact or
tooling workaround.

---

## Packet ingestion & processing pipeline

1. **`TelemetryClient`** (`F1Server.Service`) opens a `UdpClient` on the telemetry
   port (`20777` by default) and a `TcpListener` on the replay port (telemetry port
   + 1, `20778` by default) and receives asynchronously.
2. Every received packet goes to **`PacketProcessor.ProcessPacket`**
   (`F1Server.Service/Runtime/PacketProcessor.cs`), which tracks session and game
   version changes and hands the raw bytes to `PacketAnalyzer.GetPacketData`.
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
   SessionHistory, CarStatus, CarTelemetry, FinalClassification, TimeTrial,
   LapPositions, Motion). Processors are cached **per session** and the cache is cleared
   whenever the session changes, because processor instances hold header
   information for the session they were created for and must not leak state
   across sessions.
6. The processor persists the object through **`RepositoryFactory`** (see below).

## Learned track shapes

EA publishes no track maps, and the telemetry carries no track outline either, so
the outline of every track is learned from the cars driving on it
(`F1Server.Service/Tracks`):

- The world position of a car comes from the **Motion** packet, its lap distance
  from the **LapData** packet. Both are sent as separate packets per frame, so
  **`TrackShapeRecorder`** pairs them by `FrameIdentifier` instead of using the
  latest lap distance; at low packet rates the car would otherwise have moved tens
  of meters between both packets. Only active cars on track outside the pit lane
  contribute positions, so the pit lane never becomes part of the outline.
- **`TrackShapeBuilder`** groups the positions of all cars by lap distance into
  5 m segments, takes the per-coordinate median of each segment (robust against
  spins and different racing lines), resamples the result to one point every 5 m
  starting at the start/finish line, and smooths it with a short moving average.
  Stretches of up to 50 m without a position are interpolated, which keeps
  recordings with a low packet rate usable.
- The shape is stored once the lap is covered and a car crossed the start/finish
  line afterwards, so the last stretch of the first driven lap is recorded rather
  than interpolated. `SessionProcessor` only creates a recorder when no shape of
  the track exists yet, and `MotionProcessor` stores it through
  `TrackShapeRepository`.
- Shapes are stored **per track and game version** (`TrackShapes` with its
  `TrackShapePoints`), because the world coordinates of a track can change
  between game releases. Motion packets are only decoded since F1 2021, so
  older games learn no shapes.

## Live positions

The driver tracker shows every car of the live session on the learned outline:

- **`MotionProcessor`** turns the Motion packets of a valid session into an
  immutable **`LivePositionsData`** snapshot (`LivePositionsBuilder`): one entry
  per known participant with driver, team, car number, position in the session,
  driver status, player flag and the world position X/Z (the ground plane). The
  snapshot also names the session, the track and the game version, so a client
  can load the matching shape via `GET api/Tracks/Track/{trackId}/Shape/{gameVersionId}`.
- **Why throttled by session time:** the game sends up to 60 Motion packets per
  second. A snapshot is only created when at least 0.1 s of session time passed
  (with a small tolerance for irregular packet intervals), so clients get about
  10 updates per second independent of the configured packet rate. Using the
  session time instead of the wall clock keeps the throttling deterministic for
  replays and tests, stops updates while the game is paused, and publishes
  immediately after a flashback, when the session time jumps back.
- The processing thread only replaces the snapshot reference in
  `F1ServerApplicationData.LivePositions`; it never waits for clients. The hosted
  **`LivePositionsBroadcaster`** (`F1Server.WebApi/Core`) checks every 100 ms for
  a new snapshot and sends each one once as `"LivePositionsUpdated"`. The snapshot
  is cleared when the session ends or a new one starts.
- The positions are only sent to clients that called the hub method
  `SubscribeLivePositions` (group `LivePositions`), because ten updates per second
  with 20+ cars are wasted bandwidth for pages without the tracker.
  `UnsubscribeLivePositions` leaves the group again.
- In the frontend, **`TrackMapComponent`** (`app-track-map`, shown on the live
  session page) subscribes through `SignalrService.subscribeLivePositions()`,
  which counts the subscribers, joins the group once connected and joins again
  after an automatic reconnect, because the server forgets the groups of a
  reconnected connection. The component loads the outline for the track and game
  version named in the snapshot, draws it as SVG (`utils/trackmap.ts`) and moves
  a dot per car in team color with a 100 ms CSS transition, so the cars glide
  between two snapshots. Cars in the garage are hidden. If the outline is not
  learned yet, it is requested again every 30 seconds. A legend next to the map
  lists the drivers by position; hovering a legend entry or a row of the live
  time table (input `highlightedCar`) enlarges that car, rings it and dims the
  others.
- The **Tracks** page shows the learned outline instead of the stored track
  image once one exists. `GET api/Tracks/Track/{trackId}/Shape` returns the
  outline of the most recent game version (by game version year), because the
  tracks page lists sessions of all game versions.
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
  `AsNoTracking()` queries, plus a shared `LastError` property. `LastError` exists
  specifically to let a caller distinguish "the repository caught an exception"
  from "the query legitimately found nothing" — both would otherwise look like a
  `null`/empty result to the caller.
- **Provider selection is runtime configuration, not a build-time choice.**
  `F1ServerDbContext.DetectServerType()` reads `F1SERVER_DATABASE_TYPE`
  (`1` = MariaDB/MySQL, `2` = MSSQL, `3` = PostgreSQL, `99` = EF Core in-memory,
  used only by `F1Server.Tests`; unset defaults to `1`/MariaDB). One Docker image
  therefore serves all three supported databases — the provider is picked by an
  environment variable, not by shipping separate images per database.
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
  [`AGENTS.md`](../AGENTS.md)).

## Web API & real-time updates

- **`WebHosting.cs`** (`F1Server.WebApi`) is the composition root: it registers
  the business services (`ChampionshipService`, `CarTelemetryService`, etc.) so
  that "the controllers stay limited to the transport concerns", wires up
  Swagger, `HybridCache` (5-minute default expiration), a permissive CORS
  policy, static file serving for the Angular build, and maps the SignalR hub.
- **Why `HybridCache` instead of plain `IMemoryCache`:** `HybridCache` combines
  a local in-process L1 cache with an optional distributed L2 cache behind the
  same API. Only the L1 layer is used today, but the choice was made
  deliberately so that a distributed cache (e.g. Redis) could be added later —
  for example to share cache state across multiple service instances — without
  changing any of the caching call sites throughout the code.
- **Controllers stay thin** by design: business logic lives in services/processors,
  controllers only translate HTTP requests into service calls.
- **`LiveSessionHub`** (`/live`) only offers the server-invokable methods
  `SubscribeLivePositions` / `UnsubscribeLivePositions` for the group of the live
  positions (see [Live positions](#live-positions)). All other broadcasting is
  driven by `LiveSessionController`. The first `GET api/LiveSession` request starts
  its `TimerManager` polling. On every tick it sends `"IsLiveSession"` so late-joining
  clients receive the current state. It also sends `"LiveSessionDataUpdated"` on
  every tick when live session data exists. Both go to every connected client via
  `IHubContext<LiveSessionHub>.Clients.All.SendAsync`. The hub is a
  broadcast channel, not an RPC endpoint.
- **No authentication or authorization is implemented.** Every controller action
  and the `/live` hub are anonymously reachable; this is a documented, deliberate
  fact (see [`AGENTS.md`](../AGENTS.md)), not an oversight to silently work
  around. Do not describe cookie- or OAuth-based authentication as configured —
  it isn't. Because of this, mutating endpoints must use the matching HTTP verb
  (`POST`/`PUT`/`DELETE`, never `GET`) so state-changing calls cannot be triggered
  by a plain link, an `<img>` tag, or another cross-site request — that verb
  discipline is the actual safety net in the absence of auth.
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
- Activation is **conditional and per-signal**: startup only attempts to
  configure observability when `F1SERVER_OTLP_TARGET` parses to a known numeric
  value *and* at least one of `F1SERVER_OTLP_TRACES_URL` /
  `F1SERVER_OTLP_METRICS_URL` / `F1SERVER_OTLP_LOGGING_URL` (or the legacy
  `F1SERVER_OTLP_URL` fallback for traces) is set. Each signal is then enabled
  independently based on whether its own endpoint variable is present. When
  nothing is configured, startup logs that observability is unavailable and the
  service keeps running normally. In other words, the application does not
  require an OpenTelemetry collector to function — observability is opt-in
  infrastructure layered on top of a service that works without it, which
  matters for anyone running the Docker image standalone without the rest of an
  observability stack.
- All exporters use OTLP/**gRPC**, so configured endpoints must point at a
  gRPC-capable collector (typically port `4317`).

## Desktop tools and F1Server.Shared

- **`F1Server.Shared`** is referenced only by `F1ReplayClient` and
  `F1SessionFolderRename` (and by `F1Server.Tests`, to test that shared code) —
  never by the server projects (`F1Server`, `F1Server.Service`,
  `F1Server.WebApi`, …). It holds session-file detection and filesystem helpers
  that are only relevant to local desktop tooling working with recorded packet
  captures on disk; the live UDP/DB pipeline has no use for them, which is why
  the boundary is kept strict rather than folding this into a shared core
  library.
- **`F1ReplayClient`** (WPF) replays previously recorded packet files to the
  service's TCP replay port, so a session can be re-processed without a live
  game running. By default the packets are sent as fast as possible; the option
  *Replay in real time* paces them by the session time in their headers
  (`RealTimePacer` in `F1Server.Shared`), which is needed whenever the live view
  is observed or recorded, e.g. for the [demo](#frontend-architecture).
- **`F1PacketTester`** (console) reads recorded packet files from disk and runs
  them through packet analysis for format verification/debugging outside the
  live pipeline.
- **`F1SessionFolderRename`** (console) renames session subfolders of logged
  packet captures via a dedicated `FolderRenameProcessor`.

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
  `HubConnectionBuilder` (with automatic reconnect) for the live `/live` hub
  feed. Reuse `SignalrService` for any new live-update feature instead of
  opening a second hub connection.
- **Static demo without a server.** The build configuration `demo` replaces
  `environment.ts` and `src/app/demo/demo-providers.ts` (empty in every other
  build, so no demo code ships in the Docker image) and adds two providers:
  `DemoApiInterceptor` maps every `api/...` GET request to a lower-case JSON file
  in `demo-data/api` (mutating requests fail with 405), and `DemoSignalrService`
  overrides `SignalrService.createConnection` with a `DemoHubConnection` that
  replays `demo-data/live/recording.json` in a loop with the same messages and
  rates as the hub. **Why this way:** the components call `HttpClient` and
  `SignalrService` directly, so swapping both at the DI level keeps every
  component unchanged and the demo cannot drift from the real data flow. The
  data in `F1ServerApp/src/demo-data` is real server output, recorded and
  exported - and anonymized - by `F1ServerApp/demo/export-demo-data.mjs`,
  because synthetic data cannot produce learned track shapes or plausible live
  positions. Asset URLs must stay relative to the base href (`assets/...`), since
  the demo is served below `/F1-Telemetry/`.

## Deployment

- The service and the web app ship as **two separate Docker images**, each
  built from its own multi-stage Dockerfile (`Dockerfile` at the repo root, and
  `F1ServerApp/Dockerfile`):
  - Service: `dotnet/sdk:11.0-alpine` build → publish → `dotnet/aspnet:11.0-alpine`
    runtime. Exposes the telemetry UDP port, the replay TCP port, and the HTTP
    API/SignalR port; health-checked via `GET /api/serverhealth`.
  - Web app: `node:26-alpine` build (`npm ci && npm run build`) → `nginx:1-alpine`
    runtime serving the compiled Angular bundle; health-checked via
    `GET /api/health`.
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
    result does. Every SonarQube step, and the restore/build/test steps that feed
    it, are skipped whenever `SONAR_TOKEN` is empty — which is always true for
    Dependabot-triggered and fork-PR runs, since GitHub does not expose repository
    secrets to them; `build-test` still runs and still gates the PR in that case.
  - `build-frontend` builds `F1ServerApp` with `npm ci --force --ignore-scripts`
    across a Node.js version matrix (`24`, `26`) and runs the frontend tests with
    `npm test -- --watch=false` (Vitest in jsdom). The demo workflow uses the same
    npm install flags; the frontend Docker image build uses plain `npm ci`.
  - `decision-records` runs `.squad/tools/decision-check.py --require-history
    --tags-fetched` on the full history, so a decision record that a release tag
    contains can only change its status.
- **CodeQL (`.github/workflows/codeql.yml`)** runs a C#-only security analysis on
  push to `main`, on every pull request, and on a weekly schedule (Mondays,
  04:00 UTC), building the same restricted `F1Server/F1Server.csproj` project set as
  CI.
- **Release (`.github/workflows/release.yml`)** triggers only on pushing a tag
  matching `v*.*.*`. It rebuilds and retests the backend — intentionally without any
  SonarQube step, so a release can never fail or be blocked by SonarQube status;
  that only runs in CI's `sonar-analyze` job, on `main` pushes and pull requests —
  then builds and pushes the two [Deployment](#deployment) Docker images independently — server
  (`networlddev/f1-telemetry`) and web app (`networlddev/f1-telemetry-app`) — each
  tagged with both the version derived from the tag (`v1.2.3` → `1.2.3`) and
  `latest`. The workflow pins each image's base layer by resolving
  `mcr.microsoft.com/dotnet/aspnet:11.0-alpine` and `nginx:1-alpine` to their current
  digest and passing it in as a `BASE_*_DIGEST` build arg, so a release records the
  exact base image it was built against rather than floating on a mutable tag. The
  job finishes by creating a GitHub Release for the tag with auto-generated release
  notes plus a short list of the two published image references.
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
