# GitHub Copilot Instructions for F1-Telemetry

These instructions apply to the F1-Telemetry solution. Keep suggestions aligned with the current repository state instead of generic defaults.

---

## Additional documentation

These documents are binding project conventions, not optional background reading:

- [`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) — current system architecture and the
  reasoning behind key design decisions (packet pipeline, multi-database access, hosting,
  observability, frontend bootstrap). Read it before proposing structural changes, and keep
  it up to date when a change alters the architecture it describes.
- [`docs/UNIT_TESTS.md`](../docs/UNIT_TESTS.md) — binding test conventions for
  `F1Server.Tests` (naming, structure, assertions, what not to introduce). Follow it
  whenever adding or changing tests, in addition to the [Testing](#testing) section below.

---

## Git workflow

- Never run `git commit`, `git push`, create branches, or perform other Git write operations without explicit user approval
- Read-only Git commands such as `git status`, `git diff`, and `git log` are allowed
- After making changes, summarize the modifications before proposing a commit

### Commit messages

- Subject line: maximum 80 characters
- Do not end the subject line with a period
- Do not write the message in the first person
- Keep the body concise, usually 3-5 sentences
- Do not add AI-attribution trailers (e.g. `Co-Authored-By: Claude`, session URLs) unless the
  user explicitly asks for them

### Pull requests

- Always write the PR title and description in English, regardless of the language used in the
  conversation, issue, or user request
- Never mention Claude, Copilot, Anthropic, "Claude Code", AI assistance, or any session/
  co-authorship link in the PR title or description. This includes footers such as "Generated
  with Claude Code" and session URLs
- Follow the PR template in `.github/pull_request_template.md`. Use its sections and do not add
  extra sections beyond it
- Do not add a "Validation", "Verification", "Testing", or similar section that lists
  `reihitsu-format`, `dotnet build`, `dotnet test`, or other build/test commands. Build and tests
  run automatically as PR checks, so restating them in the description is unnecessary
- This applies to every PR created for this repository, whether opened directly or through a
  skill (see `fix-issue`, `publish-pr`, `review-pr`, `rereview-pr` in `.claude/skills`)

---

## Solution overview

F1-Telemetry is a multi-project .NET and Angular solution for receiving, processing, storing, and visualizing telemetry data from EA F1 games.

- Backend: .NET 11
- Frontend: Angular 22
- Databases: Microsoft SQL Server, MySQL/MariaDB, PostgreSQL
- Observability: OpenTelemetry, metrics, tracing, structured logging
- Delivery: Docker images and Azure Pipelines

### Main projects

| Project | Purpose |
|---|---|
| `F1Server` | Main host and startup application |
| `F1Server.Core` | Core logic, packet contracts, enums, exceptions |
| `F1Server.Data` | DTOs, view data, shared data models |
| `F1Server.Db` | `F1ServerDbContext`, repositories, entity tables |
| `F1Server.Db.*Migrations` | Provider-specific EF Core migrations |
| `F1Server.Service` | Business logic and packet processing |
| `F1Server.Telemetry` | Telemetry logging and telemetry-specific runtime work |
| `F1Server.WebApi` | Controllers, hubs, caching, authentication, hosting |
| `F1Server.Observability` | Metrics, tracing, logging configuration |
| `F1Server.Shared` | Shared helpers for the desktop tools (session file detection and file utilities); referenced only by `F1ReplayClient` and `F1SessionFolderRename`, not by the server projects |
| `F1Server.Tests` | MSTest-based automated tests |
| `F1ServerApp` | Angular frontend |
| `F1ReplayClient` | Replay client |
| `F1PacketTester`, `F1SessionFolderRename` | Supporting tools/utilities |

### Architectural expectations

- Keep controllers thin and move business logic into services or processors
- Keep database access inside repositories
- Reuse `RepositoryFactory` and `RepositoryBase` patterns instead of bypassing them
- Follow existing packet processing flow: analyzers/factories select specialized processors
- Preserve multi-database support when changing persistence code
- Preserve observability hooks when changing important workflows

---

## .NET and C# conventions

### Project configuration

- Target framework is `net11.0`
- Nullable reference types are enabled
- Implicit usings are enabled in the solution
- XML documentation files are generated
- Central package management is used via `Directory.Packages.props`
- `GlobalSuppressions.cs` is linked across projects
- Assembly metadata and the placeholder version `0.0.0` are set in `Directory.Build.props`; the real version is injected from the `vX.Y.Z` git tag by the release workflow, so never bump versions in the repository
- The solution file format is `.slnx`

### Naming

- Types, methods, properties, and enums use PascalCase
- Private fields use `_camelCase`
- Interfaces use `I` prefixes
- Repository classes end with `Repository`
- Controllers end with `Controller`
- DTO and projection classes typically end with `Data` or `ViewData`
- Test classes end with `Tests`

### Formatting and structure

- Use file-scoped namespaces
- Keep `using` directives outside the namespace
- Group `using` directives by system, project, then third-party namespaces
- Use 4 spaces for indentation and Allman braces
- Prefer `var` where the type is obvious
- Do not use primary constructors
- Do not use `this.`
- Prefer explicit `using (...) { }` blocks
- Method chaining: first call on the same line as the receiver; every subsequent line's dot must
  align exactly under the dot of that first chained call (Reihitsu rule `RH5201`)
- Object initializers with more than one member go one property per line with braces on their own
  line (`RH5301`); array/collection initializers never end with a trailing comma (`RH5410`)
- Run `reihitsu-format <path>` to auto-fix layout-only findings instead of hand-formatting; it does
  not fix naming rules such as `RH4103`
- Regions are used extensively and should match the surrounding file style, for example:
  - `#region Fields`
  - `#region Constructors`
  - `#region Properties`
  - `#region Methods`
  - `#region Controller methods`
  - `#endregion // Fields`

### Documentation

- Add XML documentation to all public members
- Document non-public members as well, including private fields and private properties
- Do not add `<remarks>`
- Every method with a return type must have a `<returns>` tag
- Use `/// <inheritdoc/>` for interface implementations where appropriate
- Keep documentation in English

### Coding style

- Prefer constructor injection with private readonly fields
- Use `ILogger<T>` instead of console output
- Prefer structured logging
- Use `condition == false` instead of `!condition` when touching code that follows this project style
- Prefer `is null` and `is not null` for reference checks
- Use `string.IsNullOrEmpty(...)` or `string.IsNullOrWhiteSpace(...)` for string checks
- Keep async I/O operations async end-to-end
- Avoid broad catches and silent fallbacks unless an existing surrounding pattern requires them

---

## Build warnings and formatting

- The `Reihitsu.Analyzer` NuGet package runs during every build. A clean build must show **0
  warnings** from any `RH####` rule (chain alignment `RH5201`, initializer formatting
  `RH5301`/`RH5410`, member naming `RH4103`, etc.) — `.editorconfig` disables eleven
  `RH####` rules (RH0396, RH0428, RH2008, RH2009, RH2102, RH2111, RH4119, RH4124, RH7004, RH8027,
  RH8306; the size and complexity limits RH2008/RH2009/RH2111 only until the existing oversized
  members are refactored, permanently for migrations and seed data), every other rule is active
  project-wide
- Rebuild fully (delete `obj`/`bin` if in doubt) before concluding a change is warning-free, since
  Roslyn does not always re-emit analyzer warnings for unchanged files
- Use the `reihitsu-format` global dotnet tool (`reihitsu-format --check|--dry-run|<path>`) to
  auto-fix layout-only findings instead of formatting by hand; it does not fix naming rules

---

## Data access and EF Core

### Repository pattern

- Create repositories through `RepositoryFactory`
- Dispose repository factories with `using`
- Base classes are `RepositoryBase` and `RepositoryBase<TQueryable, TEntity>`
- Typical access pattern:

```csharp
using (var dbFactory = RepositoryFactory.CreateInstance())
{
    var sessionRepository = dbFactory.GetRepository<SessionRepository>();
}
```

### Entity Framework Core

- `F1ServerDbContext` lives in `F1Server.Db`
- Migrations are split by provider:
  - `F1Server.Db.MsSqlMigrations`
  - `F1Server.Db.MySqlMigrations`
  - `F1Server.Db.PostgreSqlMigrations`
- Keep provider-specific migration histories in sync when schema changes require it

### Naming Convention

- The **first** migration is always named `InitialCreate`
- All subsequent migrations are named `Update` followed by an incrementing number: `Update1`, `Update2`, `Update3`, etc.
- **File names** are clean without timestamps: `InitialCreate.cs`, `Update1.cs`, etc.
- The `[Migration]` attribute **must keep the auto-generated timestamp** prefix (e.g. `[Migration("20260406161452_InitialCreate")]`) — EF Core tooling requires the `yyyyMMddHHmmss_Name` format internally
- Each migration consists of:
  - `{Name}.cs`
  - `{Name}.Designer.cs`
  - `F1ServerDbContextModelSnapshot.cs`

### Migration command

Run migrations against the matching provider project and use `F1Server` as the startup project, for example:

```bash
dotnet ef migrations add Update14 --project F1Server.Db.MsSqlMigrations --startup-project F1Server
```

When creating a new migration:

1. Determine the next number by checking existing `Update*.cs` files in the `Migrations` folder
2. Run: `dotnet ef migrations add UpdateN --project F1Server.Db.<Provider>Migrations --startup-project F1Server`
3. Rename the generated files to remove the timestamp prefix (e.g. `20260406161452_Update1.cs` → `Update1.cs`)
4. **Do NOT** change the `[Migration]` attribute or class name — keep them as generated
5. Verify both `.cs` and `.Designer.cs` files exist and are consistent

---

## Web API and hosting

- API controllers live in `F1Server.WebApi\Controllers`
- Use `[ApiController]` and `[Route("api/[controller]")]`
- Keep controller actions async where I/O is involved
- SignalR hubs live in `F1Server.WebApi\Hubs`
- Web hosting configuration lives in `F1Server.WebApi\WebHosting.cs`
- Keep Swagger, CORS, authentication, SignalR, and cache wiring consistent with existing setup
- The application uses `HybridCache` and `IMemoryCache`; reuse existing cache patterns instead of inventing new ones

### Authentication

- No authentication or authorization is currently implemented; every controller action and the `/live`
  SignalR hub are anonymously reachable
- Do not describe cookie or OAuth (Google/Facebook/Microsoft) authentication as configured — it is not
- Mutating endpoints must use the appropriate HTTP verb (`HttpPost`/`HttpPut`/`HttpDelete`) instead of
  `HttpGet`, so they cannot be triggered by a simple link or cross-site request

---

## Observability

- Observability code lives in `F1Server.Observability`
- Reuse existing metrics and tracing abstractions such as `AppMetrics`
- Prefer extending existing counters, gauges, and histograms over introducing duplicate instruments
- Keep OpenTelemetry configuration aligned with existing endpoint and target settings

---

## Frontend conventions

- Frontend code lives in `F1ServerApp`
- Angular uses TypeScript 6.x and Angular 22 packages
- The app already mixes modern Angular bootstrap APIs with existing module-based structure; follow the surrounding pattern in the files you touch
- Keep file names in kebab-case
- Keep component and service class names in PascalCase
- Avoid `any`; prefer explicit types and shared interfaces from the app's data models
- Reuse the existing SignalR service for live updates
- Keep API contracts aligned with backend `Data` and `ViewData` models

---

## Testing

- Test project: `F1Server.Tests`
- Test framework: MSTest
- Assertions: MSTest `Assert` APIs only
- Do not introduce FluentAssertions
- Coverage tooling: `coverlet.collector`
- Test initialization uses `[AssemblyInitialize]` in `TestInitializer`

### Naming

- Test class: `{Feature}Tests`
- Test method: `{Class}{Scenario}{ExpectedResult}` — PascalCase, concatenated, no underscores;
  the `RH4103` analyzer rejects underscores in member names

Example:

```csharp
[TestMethod]
public void PacketHeaderCheckGameVersionReturns2025()
```

### Usings in F1Server.Tests

- The project has `<ImplicitUsings>enable</ImplicitUsings>` plus the MSTest SDK's own global
  usings, so `System`, `System.Collections.Generic`, `System.IO`, `System.Linq`, `System.Net.Http`,
  `System.Threading`, `System.Threading.Tasks`, and `Microsoft.VisualStudio.TestTools.UnitTesting`
  are already available everywhere in this project
- Do not add explicit `using` directives for those namespaces in new test files; only add `using`
  for namespaces that are not implicitly global (e.g. `F1Server.Db.Entity`)

### Assertions

- Always provide assert messages
- For async exception checks, use `Assert.ThrowsExactlyAsync<T>(...)` (MSTest 4.x;
  `ThrowsExceptionAsync` no longer exists — only `Throws`, `ThrowsAsync`, `ThrowsExactly`,
  `ThrowsExactlyAsync` are available)
- Prefer the specific MSTest `Assert`/`CollectionAssert` method over `Assert.IsTrue`/`Assert.IsFalse`
  wrapping a boolean expression, e.g. `Assert.Contains(expected, collection, message)` instead of
  `Assert.IsTrue(collection.Contains(expected), message)` — SonarQube flags the latter

---

## Common change patterns

### Adding or changing backend behavior

1. Update core/data/entity types where needed
2. Update repositories for persistence changes
3. Update services or processors for business logic
4. Update Web API controllers or hubs only for transport concerns
5. Extend observability if the change affects important runtime behavior
6. Update MSTest coverage

### Adding or changing frontend behavior

1. Update or add typed models in the Angular app
2. Reuse existing services for HTTP or SignalR communication
3. Keep UI state and transformation logic close to the feature component
4. Keep backend and frontend contract names synchronized

---

## What to avoid

- Do not apply guidance from unrelated projects such as SeriesOverwatch
- Do not switch the test stack away from MSTest
- Do not document the project as `.NET 9`, `xUnit`, or Angular standalone-only
- Do not collapse multi-database support into a single provider assumption
- Do not bypass repositories with ad-hoc database access in higher layers
