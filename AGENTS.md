# AGENTS.md

The rules for every AI coding agent working in this repository: Codex, Kimi Code and GitHub Copilot's coding
agent read this file directly, Claude Code through the `@AGENTS.md` import in [`CLAUDE.md`](/CLAUDE.md), and
GitHub Copilot's code review and chat through [`.github/copilot-instructions.md`](/.github/copilot-instructions.md),
which the template's `adopt-template` skill generates from it: everything from the first `##` heading on is
identical in both files (Claude Code's `@` import lines aside), so a change to it is made in both, and
`.squad/tools/config-check.py` fails when they differ. This file is a summary; the binding, detailed references
are [`ARCHITECTURE.md`](/docs/ARCHITECTURE.md) (how the system is put together and why),
[`CONTRIBUTING.md`](/docs/CONTRIBUTING.md) (workflow, PR conventions, versioning),
[`UNIT_TESTS.md`](/docs/UNIT_TESTS.md) (test conventions — **unit tests are mandatory for new code**) and
[`.squad/stack.md`](/.squad/stack.md) (toolchain and commands). Read them before making a non-trivial change;
when this file and one of them appear to disagree, treat that as a sync bug to fix, not as license to pick either
one.

## What this project is

<!-- project:begin overview -->
F1-Telemetry is a multi-project .NET and Angular solution for receiving, processing, storing, and visualizing
telemetry data from EA F1 games. The .NET service (`F1Server`) listens for the game's UDP telemetry (and recorded
packets from the replay client), stores sessions in Microsoft SQL Server, MySQL/MariaDB or PostgreSQL and serves a
REST API and a SignalR hub; the Angular web app (`F1ServerApp`) shows live and historical data. Both ship as Docker
images for self-hosted deployments. See [`ARCHITECTURE.md`](/docs/ARCHITECTURE.md) for how it fits together.

- Backend: .NET 11 (`net11.0`); frontend: Angular 22, TypeScript 6.x; solution file format `.slnx`.
- Databases: Microsoft SQL Server, MySQL/MariaDB, PostgreSQL. Observability: OpenTelemetry metrics, tracing and
  structured logging. Delivery: Docker images built by GitHub Actions on a `vX.Y.Z` tag.
- [`ARCHITECTURE.md`](/docs/ARCHITECTURE.md) is binding: read it before proposing structural changes (packet
  pipeline, multi-database access, hosting, observability, frontend bootstrap), and keep it up to date when a change
  alters the architecture it describes. [`dependency-decisions.md`](/docs/dependency-decisions.md) records why
  particular NuGet packages and versions are used.
- Do not document the project as `.NET 9`, `xUnit`, or Angular standalone-only, and do not apply guidance from
  unrelated projects such as SeriesOverwatch.
<!-- project:end overview -->

## Golden rules

- **Never commit or push to `main`** — no one, not even with approval. Every change goes through a
  separate branch and a pull request.
- **Commits and pushes to a feature branch are always allowed** without asking (squad members never commit
  or push: `.squad/team.md`, *Git and GitHub*): commit finished work and push it to the current feature
  branch (creating that branch off `main` if needed), so nothing is lost when a session ends. Force-pushing
  or otherwise rewriting published history, deleting branches, and creating other tags still need explicit
  user approval.
- **Only the Product Manager creates releases, by hand.** No agent (orchestrator, member or plain session)
  creates or pushes a release tag (`v*`) or a GitHub release, not even with approval: it prepares the release
  (documentation, release notes, checks) and hands over.
- **Pull requests are only opened by the squad or by the user.** The `squad-issue` and `squad-spec`
  skills open a PR once it is approved (`.squad/routing.md`, *PR approval*); outside the squad, a PR is
  opened only when the user explicitly asks for one (e.g. by running the `create-pr` skill). Never open a PR
  on your own initiative.
- **A change made outside the squad that touches a security area** — one listed in
  [`.squad/project.md`](/.squad/project.md) (*Security areas*), a CI workflow (any change to it: permissions,
  secrets, triggers, the actions it uses), Docker or build configuration, or a dependency — is reviewed before it
  is merged: `create-pr` adds Security's diff review to its review loop, and a pull request opened another way
  (by hand, from a plain session) gets a `review-pr` run whose findings are worked in that pull request.
- Run *Format* from [`.squad/stack.md`](/.squad/stack.md) after editing code and before building; CI is
  not meant to find formatting issues (in the squad skills: `.squad/team.md`, *Shared rules*).
- A changed file may not carry **any analyzer diagnostic of any severity**, including info-level ones the
  build never shows as warnings but the CI code analysis (e.g. SonarQube Cloud) reports. Check with the
  *Analyzer gate* from `.squad/stack.md` and fix every finding before the work is done (in the squad skills,
  the Code Officer owns this).
- New or changed production code needs unit tests until the *Coverage gate* in `.squad/stack.md` passes:
  **at least 80 % coverage** on new or changed lines (with the branch conditions the coverage report records, as
  SonarQube counts them) and line coverage overall (the thresholds live in
  `.squad/tools/squad_settings.py`, see [`UNIT_TESTS.md`](/docs/UNIT_TESTS.md#code-coverage)).
<!-- stack:begin golden-rules -->
- Add new packages via **Central Package Management** (`Directory.Packages.props`); do not put version
  numbers in individual `.csproj` files.
- Every C# project uses the **Reihitsu.Analyzer** and the **SonarAnalyzer.CSharp** rules, so SonarQube
  issues surface in the local build, not first in the CI analysis. A build must finish with **zero
  Reihitsu (`RH####`) warnings and errors**.
- Wrap every type's members in `#region` blocks **as you write the code** — never leave a type
  un-regioned and never add the regions only after an analyzer warning.
<!-- stack:end golden-rules -->

## Commit messages and pull requests

- Commit subject: one summary of **no more than 80 characters**, no trailing period, not in the first
  person. A body only where the subject does not explain the change; pull requests are squash-merged, so
  branch commits never reach `main` and may simply name the pipeline step.
- Pull request title `[area] Description` (areas in `docs/CONTRIBUTING.md`), description of **3–5
  sentences** on what changed and why: they become the commit on `main`.
- Everything written to the repository or to GitHub — code, comments, documentation, commit messages, PR
  titles and descriptions, review comments — is in **English**, regardless of the conversation's language.

## Commands

<!-- stack:begin commands -->
Run from the repository root, where the solution file lives, in this order: *Restore*, *Format*, *Build*,
*Test*, *Analyzer gate*, and after *Test with coverage* the *Coverage gate*. Use the commands of those names
in `.squad/stack.md` as they stand, never a copy from memory: they carry the solution name, the build
configuration the project tests in, and the formatter's `--force` (`reihitsu-format` asks for confirmation
for more than 25 files and, without a terminal, formats nothing). The formatter is restored from the repository's tool
manifest (`.config/dotnet-tools.json`) with `dotnet tool restore` and run as `dotnet tool run reihitsu-format`.
<!-- stack:end commands -->

All commands, with what each one checks, are listed in [`.squad/stack.md`](/.squad/stack.md).

## Architecture

<!-- project:begin architecture -->
| Project | Purpose |
|---|---|
| `F1Server` | Main host and startup application |
| `F1Server.Core` | Core logic, packet contracts, enums, exceptions |
| `F1Server.Data` | DTOs, view data, shared data models |
| `F1Server.Db` | `F1ServerDbContext`, repositories, entity tables |
| `F1Server.Db.*Migrations` | Provider-specific EF Core migrations (MsSql, MySql, PostgreSql) |
| `F1Server.Service` | Business logic and packet processing |
| `F1Server.Telemetry` | Telemetry logging and telemetry-specific runtime work |
| `F1Server.WebApi` | Controllers, hubs, caching, authentication, hosting |
| `F1Server.Observability` | Metrics, tracing, logging configuration |
| `F1Server.Shared` | Shared helpers for the desktop tools (session file detection and file utilities); referenced only by `F1ReplayClient` and `F1SessionFolderRename`, not by the server projects |
| `F1Server.Tests` | MSTest-based automated tests |
| `F1ServerApp` | Angular frontend |
| `F1ReplayClient` | Replay client (WPF) |
| `F1PacketTester`, `F1SessionFolderRename` | Supporting tools/utilities |

Architectural expectations:

- Keep controllers thin; move business logic into services or processors.
- Keep database access inside repositories; do not bypass them with ad-hoc database access in higher layers. Reuse
  the `RepositoryFactory` and `RepositoryBase` patterns.
- Follow the existing packet processing flow: analyzers/factories select specialized processors.
- Preserve multi-database support when changing persistence code; never collapse it into a single provider
  assumption.
- Preserve observability hooks when changing important workflows.
- Changes to repository queries (EF Core navigation assumptions), the `/live` SignalR hub and the caches get
  particular review attention.

Common change patterns:

- **Backend:** update core/data/entity types → repositories → services/processors → Web API controllers/hubs
  (transport only) → observability → MSTest coverage.
- **Frontend:** update/add typed models → reuse the existing HTTP/SignalR services → keep UI state and transformation
  logic close to the feature component → keep contract names synchronized with the backend `Data`/`ViewData` models.
<!-- project:end architecture -->

## Project configuration

<!-- stack:begin configuration -->
- **Target framework** set once in `Directory.Build.props` (a project file names only a platform of the same major,
  `net11.0-windows`), with **nullable reference types**, **implicit usings**, **documentation XML**,
  `TreatWarningsAsErrors`, `EnforceCodeStyleInBuild` and `AnalysisLevel` `latest-recommended` for every project;
  `dotnet_config.py` checks the build structure in the *Analyzer gate* (`.squad/stack.md`).
- **Central Package Management** via `Directory.Packages.props`; never put versions in individual
  `.csproj` files.
- **Reihitsu.Analyzer** and **SonarAnalyzer.CSharp** are dev dependencies in every project (via
  `Directory.Build.props`).
- **Analyzer rules** and their severities come from the template, the same in every .NET repository: the
  `squad:dotnet-rules` and `squad:sonar-rules` blocks of `.editorconfig`, written by `.squad/tools/dotnet-rules.py`
  and `sonar-rules.py`; never set them outside the blocks (a rule the code does not meet yet: `DOTNET_RULES_PENDING`,
  `.squad/stack.md`, *Analyzer gate*).
- **Solution format** is `.slnx` (XML-based) at the repository root.
<!-- stack:end configuration -->
<!-- project:begin configuration -->
- `LangVersion` `latest`; assembly metadata and the placeholder version `0.0.0` are set in `Directory.Build.props`.
  The real version is injected from the `vX.Y.Z` git tag by the release workflow, so never bump versions in the
  repository (see [`ARCHITECTURE.md`](/docs/ARCHITECTURE.md#cicd--releases)).
- `GlobalSuppressions.cs` is linked into every project and holds only analyzer suppressions scoped to a namespace or
  member, each with its own justification; its `.editorconfig` section switches off IDE0076 for it, since an entry
  resolves only in the assembly that contains its target. Generated EF Core migrations get their exemptions from the
  `[**/Migrations/*.cs]` section after the template's blocks, the seed data from `[**/Seed/*.cs]`.
- The analyzers run during every build. Prefer `reihitsu-format` (*Format* in `/.squad/stack.md`) over
  hand-formatting for layout findings (chain alignment `RH5201`, initializer formatting `RH5301`/`RH5410`, spacing);
  it does not fix naming rules such as `RH4103`, which need a manual rename.

Data access and EF Core:

- Create repositories through `RepositoryFactory` and dispose factories with `using`; the base classes are
  `RepositoryBase` and `RepositoryBase<TQueryable, TEntity>`:

  ```csharp
  using (var dbFactory = RepositoryFactory.CreateInstance())
  {
      var sessionRepository = dbFactory.GetRepository<SessionRepository>();
  }
  ```

- `F1ServerDbContext` lives in `F1Server.Db`. Migrations are split by provider (`F1Server.Db.MsSqlMigrations`,
  `F1Server.Db.MySqlMigrations`, `F1Server.Db.PostgreSqlMigrations`); a schema change gets a migration in all three,
  so the provider histories stay in sync.
- The first migration is `InitialCreate`, the following ones `Update1`, `Update2`, … Each consists of `{Name}.cs`,
  `{Name}.Designer.cs` and the updated `F1ServerDbContextModelSnapshot.cs`. File names carry no timestamp
  (`Update1.cs`), but the `[Migration]` attribute keeps the generated `yyyyMMddHHmmss_Name` id, which EF Core needs.
- To add one: take the next number from the existing `Update*.cs` files, run
  `dotnet ef migrations add UpdateN --project F1Server.Db.<Provider>Migrations --startup-project F1Server`, rename the
  generated files to drop the timestamp prefix without changing the `[Migration]` attribute or the class name, and
  check that `.cs` and `.Designer.cs` are consistent.

Web API and hosting:

- Controllers live in `F1Server.WebApi/Controllers` with `[ApiController]` and `[Route("api/[controller]")]`; actions
  are async where I/O is involved. SignalR hubs live in `F1Server.WebApi/Hubs`, the hosting configuration in
  `F1Server.WebApi/WebHosting.cs`. Keep Swagger, CORS, SignalR and cache wiring consistent with the existing setup;
  cache through the registered `HybridCache`, as the session list does.
- No authentication or authorization is implemented: every controller action and the `/live` SignalR hub are
  anonymously reachable. Do not describe cookie or OAuth (Google/Facebook/Microsoft) authentication as configured.
- Mutating actions use the matching HTTP verb (`HttpPost`/`HttpPut`/`HttpDelete`), never `HttpGet`, so a
  state-changing call cannot be triggered by a plain link, an `<img>` tag or a cross-site request.
- CORS allows only the origins of `F1SERVER_ALLOWED_ORIGINS` (plus the local ones in Development), never any origin,
  and never `AllowCredentials()` unless real credentialed cross-origin requests are introduced.
- A controller `POST` of an unlisted origin without a JSON content type is refused, so the web app sends JSON with every
  `POST`.
- A `/live` hub request of an unlisted origin without a connection token is refused, so the web app never sets
  `skipNegotiation`.
- `F1SERVER_ALLOWED_HOSTS` is an opt-in list of accepted host names, so no code may rely on the host check being active.

Observability: the code lives in `F1Server.Observability`; reuse its abstractions such as `AppMetrics`, extend the
existing counters, gauges and histograms instead of adding duplicate instruments, and keep the OpenTelemetry
configuration aligned with the existing endpoint and target settings.
<!-- project:end configuration -->

## Code style

<!-- stack:begin code-style -->
File-scoped namespaces; one top-level type per file; `using` outside namespace (System first); Allman
braces, always required; 4-space indent; `var` preferred; language keywords over BCL types; LINQ method
syntax only; `== false` instead of `!`; `is null` / `is not null`; no primary constructors; constructor
injection with `_camelCase` readonly fields; `#region` blocks grouped by member kind (an interface's
region named after the interface, its description not ending in "implementation"); XML docs on all
members (English, no `<remarks>`); `.ConfigureAwait(false)` in library/service code.
<!-- stack:end code-style -->
<!-- project:begin code-style -->
Beyond the stack's rules:

- Naming: PascalCase for classes, methods, properties, constants and enums (type and values, `PacketTypes.CarTelemetry`);
  `I` + PascalCase for interfaces; `_camelCase` for private fields; camelCase for parameters and locals. Type
  suffixes: `*Controller`, `*Repository`, `*ViewData` / `*Data`, `*Exception`, `*Tests`, `*Factory`.
- The main type name matches the file name; classes, interfaces, enums, structs and delegates each in their own file,
  no helper types beside the primary type. `using` directives are grouped with blank lines: System, then the
  project's own namespaces, then third-party (Microsoft, etc.).
- No `this.`; explicit `using (...) { }` blocks instead of simplified `using`; collection expressions `[]`; string
  interpolation; `ReadOnlySpan<byte>` for byte processing; every `switch` `case` block enclosed in braces.
- Regions: `#endregion` is annotated with the region's name (`#endregion // Fields`); typical order `Constants` →
  `Fields` → `Constructors` → `Properties` → `Static methods` → `Methods` → `Controller methods` → `IDisposable` →
  interface implementations, static methods before instance methods within one visibility.
- One or two parameters stay on one line; with more than two, the first stays on the line and the rest align under
  it. In a method chain the first call stays on the receiver's line and every following dot aligns under the dot of
  that first call (`RH5201`):

  ```csharp
  var updatedNames = query.Where(n => n.Id == 1)
                          .Select(n => n.Name)
                          .ToList();
  ```

- Object initializers with more than one member put one member per line with the braces on their own lines (`RH5301`);
  array and collection initializers have no trailing comma (`RH5410`).
- `string.IsNullOrEmpty(...)` / `string.IsNullOrWhiteSpace(...)` for string checks; null propagation
  (`_logger?.LogError(...)`) and coalescing (`x ??= y;`).
- Keep async I/O async end-to-end. Use `ILogger<T>` with structured logging, never console output. Avoid broad catches
  and silent fallbacks unless a surrounding pattern requires them.
- Constructors and methods are never expression-bodied; properties, accessors, lambdas and operators may be when
  single-line.
- XML documentation also on private fields and enum values; every parameter has a `<param>` and every method with a
  return type (including `Task`, `Task<T>`, `ValueTask`) a `<returns>`; `/// <inheritdoc/>` for interface
  implementations. The C# details for GitHub Copilot are in
  [`.github/instructions/csharp.instructions.md`](/.github/instructions/csharp.instructions.md).

Frontend (`F1ServerApp`): the app mixes modern Angular bootstrap APIs with a module-based structure, so follow the
surrounding pattern in the files you touch. File names in kebab-case, component and service classes in PascalCase;
avoid `any` in favor of explicit types and shared interfaces; reuse the existing SignalR service for live updates.

Pull requests: a PR description follows the sections of `.github/pull_request_template.md` and adds no
"Validation" or "Testing" section that lists build or test commands; CI runs them as checks.
<!-- project:end code-style -->

## Testing

<!-- stack:begin testing -->
**Unit tests are mandatory for newly written code.** MSTest with its own `Assert` / `CollectionAssert` (no
FluentAssertions); test doubles as `docs/UNIT_TESTS.md` (*Test doubles*) prescribes —
real objects and hand-written fakes/stubs unless the project names a mocking library. Classes
`{TypeUnderTest}Tests` (`{TypeUnderTest}{Concern}Tests` when split, `docs/UNIT_TESTS.md`), methods `{Class}{Scenario}{ExpectedResult}` in PascalCase **without underscores**;
a test for a squad acceptance criterion carries its id as `[TestCategory("AC3")]` (`docs/UNIT_TESTS.md`,
*Criterion ids*); always pass an assert message. Timing through an injected `TimeProvider`, never the real clock (the narrow
exceptions, such as a time bound tested as the ratio of two durations, never an absolute one, are in
`docs/UNIT_TESTS.md`).
<!-- stack:end testing -->
Full conventions, including the project's test doubles and the checklist to run before committing a new
test, are in [`UNIT_TESTS.md`](/docs/UNIT_TESTS.md).

## Related skills

Project-specific workflow skills live under `.claude/skills/` and run in Claude Code:

- `create-pr` — verify (format, build, tests, analyzer and coverage gates), review the change locally,
  then open a PR following [`.github/pull_request_template.md`](/.github/pull_request_template.md).
- `squad-issue` — fix a bug reported in a GitHub issue with the squad pipeline of
  [`.squad/routing.md`](/.squad/routing.md): the Lead plans and picks a tier, the Devil's Advocate and Security
  join where routing calls for them, the Tester writes failing tests first, the Dev implements until the
  *Coverage gate* passes, the Code Officer clears analyzer diagnostics, the Reviewer reviews the diff, and once
  the PR is approved by checklist a PR referencing the issue opens.
- `squad-spec` — the same squad pipeline for a new feature, spec first: the Lead writes `spec.md` (scenarios,
  edge cases, the acceptance criteria) and the Devil's Advocate challenges it before `plan.md` and `tasks.md`
  are written against it, in a working folder under `specs/`; also for an issue the user calls a feature or that is
  labelled `feature`/`enhancement` (`.squad/routing.md`, *Bug or feature*).
- `decision-consolidate` — fold, split and delete unreleased decision records, lift the behavior they state into
  the area documents and fix links and index; released records stay untouched.
- `review-pr` — review an open pull request against this project's stack, analyzer, security and
  unit-test conventions, and post the findings with an explicit verdict.

Every review — before the push in `create-pr` and the squad skills, on an open pull request in `review-pr` —
runs the read-only subagent `.claude/agents/squad-reviewer.md`, which holds the checklist, the severity model
and the round semantics. The squad's members (`.squad/team.md`) run as subagents under
`.claude/agents/squad-*.md`; a hook denies them Git and GitHub writes, so only the orchestrating session
commits, pushes and posts. The pipeline, its limits and escalations are in [`.squad/routing.md`](/.squad/routing.md),
the project's guarantees, security areas and integration surface in [`.squad/project.md`](/.squad/project.md).
Working records stay under `specs/` on the work branch. A product PR never changes the squad or these
instructions (`.squad/stack.md`, `.squad/project.md`, `.squad/tools/squad_settings.py` with the files a tool
writes from it, and the project blocks of this file excepted); squad lessons become `squad` or `squad-upstream`
issues in this repository (`.squad/orchestration.md`, *Squad lessons*). The user acts as Product Manager and is
asked only in the cases `.squad/routing.md` lists (*Escalation to the Product Manager*), a feature's spec approval
among them.

Why something was built the way it was is recorded by the Lead as one decision record per decision in
[`docs/decisions/`](/docs/decisions/README.md) (unreleased records are edited in place, released ones are
append-only and superseded), not in `ARCHITECTURE.md`. What holds today —
formats, limits, error behavior, guarantees — is written once in the area document of the change in
[`docs/areas/`](/docs/areas/README.md), which the same pull request updates. Read the relevant records and area
documents before changing code they cover, and do not contradict an accepted record without changing it
(unreleased) or superseding it (released).

Two rules these skills enforce that are easy to get wrong:

- **A pull request documents the change, not how it was produced.** The internal review loop — its
  pass count, its findings, the commits that resolved them — never appears in the PR title, body or
  commit messages.
- **A finding posted as a review comment gets worked in that pull request**, blocking or not, now — never
  deferred to "the next change that touches this code". If it really should not be fixed here, reply with the
  reason or open a linked issue now — then resolve the thread.

## Pull requests, contributing and architecture

Follow [`CONTRIBUTING.md`](/docs/CONTRIBUTING.md) for branch/PR naming (`[area] Description`), the PR
checklist in [`.github/pull_request_template.md`](/.github/pull_request_template.md), and the
stability policy. Consult [`ARCHITECTURE.md`](/docs/ARCHITECTURE.md) before changing the behavior it
describes — the guarantees listed in [`.squad/project.md`](/.squad/project.md) are deliberate, not
incidental behavior.
