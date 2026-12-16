# Contributing

<!-- project:begin getting-started -->
## Getting started

### Machine setup

To begin you'll need Git and the .NET SDK. If you plan to touch the Angular frontend,
you'll also need Node.js.

The `F1-Telemetry` repository uses Git as its source control system. If you haven't
already installed it, you can download it [here](https://git-scm.com/downloads) or,
if you prefer a GUI-based approach, try [GitHub Desktop](https://desktop.github.com/).

Once Git is installed, you'll also need the .NET SDK matching the version targeted by
the solution (see [`.squad/stack.md`](../.squad/stack.md), *Toolchain*). Instructions
and downloads for your preferred OS can be found [here](https://dotnet.microsoft.com/download).

The service connects to a relational database at runtime (PostgreSQL, MariaDB/MySQL or
Microsoft SQL Server) and applies EF Core migrations automatically on startup. A local
instance of any one of these (native or via Docker) is enough for backend development;
see [`README.md`](../README.md) for a `docker-compose` example.

For frontend work, install a current Node.js LTS release matching the `F1ServerApp`
Angular/TypeScript toolchain (Angular 22, TypeScript 6.x).

The formatter `reihitsu-format` is pinned in the repository's tool manifest
(`.config/dotnet-tools.json`) at the version of the Reihitsu analyzer. Restore it once
per clone with:

```shell
dotnet tool restore
```

> [!IMPORTANT]
> The above steps are a one-time setup for your machine and do not need to be repeated
> after the initial configuration.

### Cloning the repository

Now that your machine is set up, you can clone the `F1-Telemetry` repository. Open a
terminal and run this command:

```shell
git clone https://github.com/LarsLaskowski/F1-Telemetry.git
```

Cloning via SSH:

```shell
git clone git@github.com:LarsLaskowski/F1-Telemetry.git
```

### Building and running

Use the *Restore*, *Format*, *Build* and *Test* commands of
[`.squad/stack.md`](../.squad/stack.md); they build the whole solution `F1Server.slnx`,
including the WPF client `F1ReplayClient` (it sets `EnableWindowsTargeting`, so it
compiles on Linux and macOS too). CI restores and builds only the backend entry points
(`F1Server/F1Server.csproj`, `F1Server.Tests/F1Server.Tests.csproj`), the same project
set the Dockerfile builds:

```shell
dotnet restore F1Server/F1Server.csproj
dotnet restore F1Server.Tests/F1Server.Tests.csproj
dotnet build F1Server/F1Server.csproj -c Release --no-restore
dotnet build F1Server.Tests/F1Server.Tests.csproj -c Release --no-restore
```

To see the service do useful work, start `F1Server` against one of the databases above
(configuration in [`README.md`](../README.md)) and point the game's UDP telemetry, or the
`F1ReplayClient` with recorded packets, at it.

### Building the frontend

```shell
cd F1ServerApp
npm install
npm start
```

`npm run build` and `npm test -- --watch=false` (Vitest in jsdom) are what CI runs for the
frontend.

### Running tests

Run the *Test* command (or *Test with coverage*) of [`.squad/stack.md`](../.squad/stack.md).

For detailed rules on how unit tests are structured and named, see [`UNIT_TESTS.md`](UNIT_TESTS.md).
**Unit tests are mandatory for newly written code** — see the checklist there before opening a pull
request.
<!-- project:end getting-started -->

## Submitting a pull request

Nothing is ever committed or pushed directly to `main` — every change goes through a separate branch and
a pull request.

Pull requests are merged with **Squash and merge**: the PR title becomes the single commit subject on
`main` and the description its body, so the commits on the branch are working history and need not be
curated. Keep the branch up to date by merging the current `main` into it (no force-push needed); do not
use the plain *Create a merge commit* or *Rebase and merge* buttons (see the process decisions in
[`decisions/process.md`](decisions/process.md)).

For PR naming use the following convention: `[area] Description` (no period at the end).

- For the area, use one of the areas listed below, capitalized. Issue titles use the same `[area]` prefix.
- For the description, do not reference an issue number in there. A clear, short summary of what
  the change entails is enough; there is room to elaborate in the description.

<!-- project:begin areas -->
Areas: `Core`, `Data`, `Db`, `Service`, `Telemetry`, `WebApi`, `Observability`, `Frontend`, `ReplayClient`, `Tools`,
`Tests`, `Docker`, `CI`, `Docs`.
<!-- project:end areas -->

When a PR is related to an issue, use the `Closes #issuenumber` syntax so the issue links to the
PR automatically and closes when the PR is merged.

The PR's label decides its section in the generated release notes: `.github/release.yml` lists the sections and
their labels, a PR with none of them is listed under *Other changes*, and `ignore-for-release` leaves it out.

Follow the PR template in [`.github/pull_request_template.md`](../.github/pull_request_template.md).

## Contributions from outside

Issues and pull requests from forks are welcome. Changes in this repository are spec-driven: what a feature does
is agreed as acceptance criteria before it is built, and the maintainers own those criteria.

- **Bug fixes and documentation** may come as a pull request directly. Describe how to reproduce the bug, or
  link an issue that does.
- **Features and changes of behavior start with an issue** (the feature request template). A maintainer answers
  with the proposed scenarios and acceptance criteria; open a pull request once you agree on them, and link the
  issue with `Closes #…`. A feature pull request without an agreed issue is put on hold until there is one.
- **Out of scope for an outside pull request:** the AI squad and agent instructions (`.squad/` except
  `stack.md` and `project.md`, `.claude/`, `AGENTS.md`, `CLAUDE.md`, `.github/copilot-instructions.md`), the
  text outside the `<!-- project:… -->` blocks of the template's marked files, and the workflows under
  `.github/workflows/`. The first two come from a shared template and are changed there, the workflows are the
  repository's own; the *Fork scope* check fails on the first two. Open an issue instead.
- **Checks on a fork:** pull requests from forks run without repository secrets, so the analysis that needs one
  (e.g. SonarQube Cloud) does not run there; a maintainer runs it before merging. Run the quality gates below
  locally so the pull request arrives clean. The CI run of a first-time contributor's fork waits for a maintainer's
  approval before it starts.
- Maintainers may push to your branch ("Allow edits by maintainers") or carry the change on in a branch of their
  own; you stay credited as co-author of the squashed commit.

## Quality gates

Code-style rules are documented in [`AGENTS.md`](../AGENTS.md) and in
[`.squad/stack.md`](../.squad/stack.md), and are binding for all contributions. Before opening a pull
request, run the commands from `stack.md`: *Format*, *Build*, the *Analyzer gate* (no analyzer diagnostic
of any severity in a changed file) and the *Coverage gate* (new or changed production code with the branch conditions
its report records, line coverage overall, thresholds in [`UNIT_TESTS.md`](UNIT_TESTS.md#code-coverage)). A pull request is
expected to arrive clean (see the process decisions in [`decisions/process.md`](decisions/process.md)).

<!-- project:begin releases -->
## Versioning and releases

A release is a `vX.Y.Z` tag on `main`, created manually by the maintainer; merging a PR by
itself never publishes a release. The tag is the single source of truth for the version:
nothing is bumped in the repository (`Directory.Build.props` and `F1ServerApp/package.json`
keep the placeholder `0.0.0`). Pushing the tag runs `.github/workflows/release.yml`, which
fails when the tagged commit is not on `main` (no image is pushed), otherwise rebuilds and
retests the backend, publishes the server image `networlddev/f1-telemetry` and the web app
image `networlddev/f1-telemetry-app` (tagged with the version and `latest`, with provenance and
SBOM attestations) from the `release` environment, and then creates the GitHub Release with
generated notes; `.github/workflows/demo.yml` deploys the demo
web app to GitHub Pages. Details in [`ARCHITECTURE.md`](ARCHITECTURE.md#cicd--releases).
<!-- project:end releases -->

<!-- project:begin stability -->
## Stability policy

An essential consideration in every pull request is its impact on the system. Avoid introducing
unnecessary breaking changes, performance or functional regressions, or negative impacts on usability. In
particular, preserve the guarantees listed in [`.squad/project.md`](../.squad/project.md) (*Guarantees*)
and described in [`ARCHITECTURE.md`](ARCHITECTURE.md) unless a change explicitly intends to alter one, and
preserve multi-database support and the observability hooks when changing persistence code or important
workflows.
<!-- project:end stability -->

## Reporting security issues

Do not report security vulnerabilities through public GitHub issues. See
[`SECURITY.md`](../SECURITY.md) for the private reporting process.

## License

<!-- project:begin license -->
By contributing to this project, you agree that your contributions will be licensed
under the same [MIT License](../LICENSE.md) that covers the project.
<!-- project:end license -->
