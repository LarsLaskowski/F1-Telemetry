# Plan: Service health check and image defaults do not match the configuration

Source: Issue #723
Tier: standard — `api/serverhealth` changes behavior (a production condition) and both Dockerfiles and the nginx proxy configuration change; no security control is created, changed or removed (the health endpoint was and stays anonymous, the removed volume holds data-protection keys nothing uses, fact 9).
Security areas touched: Docker configuration (`Dockerfile`, `F1ServerApp/Dockerfile`); Web app container (`F1ServerApp/conf/default.conf`, the `F1SERVER_PORT` default `docker_entrypoint.sh` substitutes)

## Problem / root cause

1. `ServerHealthController.CheckServerFeatureAvailability` (`F1Server.WebApi/Controllers/ServerHealthController.cs:103,119`) requires `TelemetryWriter.IsReady`, which is only ever `true` when the InfluxDB export is configured and InfluxDB answered its readiness check (`F1Server.Telemetry/TelemetryWriter.cs:73-88,109-131`). Metrics, tracing and logging are skipped when not configured (`:126-216`); the InfluxDB export is not, so a service without InfluxDB is always unhealthy for the image's `HEALTHCHECK` (`Dockerfile:53`).
2. `F1ServerApp/conf/default.conf:51-55` redirects 500/502/503/504 to `/50x.html`, but `F1ServerApp/Dockerfile:44` deletes nginx's own files and the Angular build has no such file.
3. `F1ServerApp/Dockerfile:52` defaults `F1SERVER_PORT` to `4811`, a port nothing listens on.
4. `Dockerfile:68` declares `VOLUME ["/root/.aspnet"]` for keys no feature uses.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The health check requires `TelemetryWriter.IsReady` whenever the server receives | `ServerHealthController.cs:99-119` (issue cites `:105-112`) | confirmed |
| 2 | `IsReady` can only become true with all four `F1SERVER_TELEMETRY_*` set | `Program.cs:293-319` (`CheckTelemetry`; the issue's `:252` is in `CheckObservability`, wrong line, right substance), `TelemetryWriter.cs:73` (client only created when `Configuration.IsConfigured`), `:115-121` (`IsReady` only set from `ReadyAsync`) | confirmed |
| 3 | `IsReady` is checked once, at construction; InfluxDB down at startup leaves it `false` until restart | `TelemetryWriter.cs:85` is the only caller of `InitializeReadinessAsync`; a related defect, out of scope | confirmed |
| 4 | The writer is always created, also without configuration; it is `null` only before `TelemetryClient` construction and after its dispose | `TelemetryClient.cs:80,1186-1191`; `Program.cs:60-62` configures telemetry before | confirmed |
| 5 | Making `IsReady` true without configuration would leak memory | Write methods enqueue into an unbounded channel when `IsReady` (`TelemetryWriter.cs:191-209`); the reader task only runs when configured (`:87`) | confirmed |
| 6 | Metrics, tracing and logging count as ready when not configured | `ServerHealthController.cs:141-145,176-180,208-212` | confirmed |
| 7 | No `50x.html` reaches the web app image | `F1ServerApp/Dockerfile:44` (`rm -rf ./*`), `:46` copies only the Angular output; `angular.json:28-30` assets are `src/assets` only; no `50x.html` under `F1ServerApp/src` | confirmed |
| 8 | A 502/504 that nginx generates for `/api` or `/live` therefore reaches the client as `404` | to verify: Dev, step 6, AC6's `curl` once on a web app image built before the `default.conf` edit prints `404` (read: `error_page` without `=code` redirects internally to the missing file; not load-bearing, the fix removes the redirect either way) | unverified |
| 9 | Nothing in the service uses ASP.NET Core data protection | no antiforgery attribute, TempData, cookie, session or authentication in production code (`grep` over `F1Server*`); `AddControllersWithViews` (`WebHosting.cs:262`) only registers it | confirmed |
| 10 | Port `80` is the service image's HTTP port and the README's Compose value | `Dockerfile:50,60`; `README.md` Compose `F1SERVER_PORT: "80"`; `4820` is only the published host port of the example | confirmed |
| 11 | `4811` appears nowhere else | `grep` over the repository (outside `specs/`) | confirmed |
| 12 | Both Dockerfiles carry hadolint findings today, which the *Analyzer gate* (`--lint-only` runs hadolint over changed Dockerfiles, any finding fails) reports once they change | `hadolint Dockerfile F1ServerApp/Dockerfile`: `Dockerfile:39` SC2086, `:52` DL3018; `F1ServerApp/Dockerfile:25` DL3059, `:38` DL3018 and DL3059 | confirmed |
| 13 | No PR workflow builds an image | `.github/workflows/ci.yml` (no `docker`), images only in `release.yml` | confirmed |

## Acceptance criteria

- AC1: `GET api/serverhealth` answers `200` for a receiving server with an initialized database whose telemetry writer is not configured, although the writer is not ready.
- AC2: `GET api/serverhealth` answers `400` when the telemetry writer is configured and not ready.
- AC3: `GET api/serverhealth` answers `200` when the telemetry writer is configured and ready.
- AC4: `GET api/serverhealth` answers `400` when there is no telemetry writer (unchanged, fails closed).
- AC5: `TelemetryWriter.IsConfigured` is `true` exactly when the writer was constructed with a complete `TelemetryConfiguration`.
- AC6: The web app image answers a request to `/api/health` with `502` when the service refuses the connection, and its nginx configuration holds no `error_page`.
- AC7: The web app image started without `F1SERVER_PORT` proxies to port `80` of `F1SERVER_HOST`.
- AC8: The service image declares `/var/f1-telemetry` as its only volume.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ServerHealthControllerGetUnconfiguredTelemetryWriterReturnsOk` | `F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs` |
| AC2 | `ServerHealthControllerGetConfiguredTelemetryWriterNotReadyReturnsBadRequest` | `F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs` |
| AC3 | `ServerHealthControllerGetReceivingServerReturnsOk` (exists; gets the category) | `F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs` |
| AC4 | `ServerHealthControllerGetWithoutTelemetryWriterReturnsBadRequest` (exists; gets the category) | `F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs` |
| AC5 | `TelemetryWriterIsConfiguredWithoutConfigurationReturnsFalse`, `TelemetryWriterIsConfiguredWithCompleteConfigurationReturnsTrue` | `F1Server.Tests/TelemetryWriterTests.cs` |
| AC6 | check: Dev, step 6, on the web app image built from the branch (below) | — |
| AC7 | check: Dev, step 6, on the same image (below) | — |
| AC8 | check: Dev, step 6, on the service image built from the branch (below) | — |

AC5's configured case uses host `http://127.0.0.1:1` (nothing listens; the failed readiness check is caught in `InitializeReadinessAsync`) and disposes the writer in a `using` block.

Image checks (Dev, step 6, after the *Image build check*; start `dockerd` as *Criteria verified only in CI* in `.squad/routing.md` says; the web app build needs `--build-arg BASE_NGINX_DIGEST=<digest>` from `docker inspect --format='{{index .RepoDigests 0}}' nginx:1-alpine` after a pull, as `release.yml:68` does, and the service build `BASE_RUNTIME_DIGEST` likewise), each result with its command in the Dev's report:
- AC6: `docker run -d -p 8089:80 -e F1SERVER_HOST=127.0.0.1 -e F1SERVER_PORT=1 <app image>`, then `curl -s -o /dev/null -w '%{http_code}' http://localhost:8089/api/health` prints `502`; `grep -c error_page F1ServerApp/conf/default.conf` prints `0`. Do not use port 80 with `127.0.0.1`: nginx would proxy to itself.
- AC7: `docker run --rm -e F1SERVER_HOST=localhost <app image> cat /etc/nginx/conf.d/default.conf` shows `server localhost:80;`.
- AC8: `docker image inspect --format '{{json .Config.Volumes}}' <service image>` prints `{"/var/f1-telemetry":{}}`.
If `dockerd` does not start or the service image cannot restore inside Docker, the Dev reports it and the orchestrator escalates (*Criteria verified only in CI*); AC6–AC8 are not replaced by reading.

## Approach

**Health check.** `ITelemetryWriter` gets `IsConfigured`; `TelemetryWriter` sets it once in its constructor from `Configuration.IsConfigured` (the value that decided whether the InfluxDB client and its tasks were created, fact 4), so it never disagrees with the writer's own state. `ServerHealthController` gets a private `CheckTelemetryWriter()` next to `CheckMetrics`/`CheckTracing`/`CheckLogging`, called from `CheckServerFeatureAvailability` in place of lines 103-108, returning:
- `false` with the warning `Telemetry writer is not available!` when `_appData.TelemetryWriter` is `null` (AC4);
- `true` when the writer is not configured (AC1);
- otherwise `IsReady`, logging the existing warning `Telemetry writer is not ready to receive data!` when `false` (AC2, AC3).
`CheckServerFeatureAvailability` shrinks; no method grows. The response bodies are unchanged (empty `200`, problem-details `400`).

**Test double.** `RecordingTelemetryWriter` (Tester): `IsReady` and the new `IsConfigured` become `{ get; init; }` properties defaulting to `true`, so its processor tests and AC3/AC4 keep their behavior.

**nginx.** Delete `default.conf:51-55` (`error_page` and `location = /50x.html`). nginx then answers errors it generates itself (`502` when the service refuses the connection, `504` on a timeout) with its built-in page and the real status; responses of the service pass through unchanged as before (`proxy_intercept_errors` stays off).

**Port default.** `F1ServerApp/Dockerfile:52` becomes `ENV F1SERVER_PORT=80` (key=value form).

**Volume.** Delete `Dockerfile:68`. An operator who mounts a volume at `/root/.aspnet` can still do so.

**Lint findings (fact 12), Code Officer, step 7.** Both Dockerfiles change, so their existing hadolint findings are cleared in this change:
- SC2086: quote the `/p:Version=${VERSION}` arguments (`"/p:Version=${VERSION}"`).
- DL3018 (both `apk add --no-cache curl`): an inline `# hadolint ignore=DL3018` with a one-line reason above the `RUN` — a version pin breaks the build as soon as Alpine replaces the package, and the base images move with their tags.
- DL3059: merge the consecutive `RUN`s hadolint names (`F1ServerApp/Dockerfile:23/25` into one `RUN` with `&&`, `:36/:38` into `RUN chmod +x /docker_entrypoint.sh && apk add --no-cache curl`, keeping the DL3018 ignore above it).
The *Image build check* runs after these edits.

Early draft PR: no

## Options considered

- Health check, chosen: `IsConfigured` on the writer. Lost: an `IsTelemetryConfigured` flag on `F1ServerApplicationData` set in `Program.CheckTelemetry` like the observability flags — a second copy of the writer's state, set by untested startup code; `IsReady` returning `true` when unconfigured — the write methods would then fill an unbounded channel nobody reads (fact 5); dropping the InfluxDB check — the issue expects configured features to count.
- nginx, chosen: remove the redirect. Lost: ship a `50x.html` (an `angular.json` asset entry or a Dockerfile `COPY`) — a file and build configuration that only reproduce nginx's built-in page; nginx generates 5xx only on proxied `/api` and `/live` calls, which the web app makes from code and never displays.
- Volume, chosen: remove. Lost: keep it — it creates an anonymous volume per container for keys nothing uses (fact 9); persist the keys deliberately — nothing to protect.
- Port: one option — `80` is the service image's port and the documented Compose value.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Core` | `Interfaces/ITelemetryWriter.cs` | new property `IsConfigured` |
| `F1Server.Telemetry` | `TelemetryWriter.cs` | implements `IsConfigured`, set in the constructor |
| `F1Server.Telemetry` | `TelemetryWriter.cs` | the four line-protocol `Append($"...")` calls pass `_cultureInfo` (CA1305, step 7 decision; output unchanged) |
| `F1Server.WebApi` | `Controllers/ServerHealthController.cs` | private `CheckTelemetryWriter()`, used by `CheckServerFeatureAvailability`; its eight log calls use `ServerHealthControllerLog` (CA1848, step 7 decision) |
| `F1Server.WebApi` | `Controllers/ServerHealthControllerLog.cs` (new) | source-generated log methods, pattern of `TracksControllerLog.cs` |
| `F1ServerApp` | `conf/default.conf` | `error_page` block removed |
| `F1ServerApp` | `Dockerfile` | `F1SERVER_PORT=80`; lint fixes |
| root | `Dockerfile` | `/root/.aspnet` volume removed; lint fixes |

## Signatures (for the Dev's skeleton)

- `F1Server.Core.Interfaces.ITelemetryWriter`: `bool IsConfigured { get; }` (in the *Properties* region, XML doc "Gets a value indicating whether the telemetry writer was created with a complete configuration").
- `F1Server.Telemetry.TelemetryWriter`: `public bool IsConfigured { get; }` with `/// <inheritdoc/>` in the *ITelemetryWriter* region beside `IsReady`, assigned in the constructor.

- `F1Server.WebApi.Controllers.ServerHealthControllerLog` (step 7 decision): `internal static partial class`, *Methods* region, each `[LoggerMessage(EventId = n, Level = ..., Message = <today's text verbatim>)] public static partial void <Name>(this ILogger logger);` — EventId 1–8 in this order: `DatabaseNotInitialized` (Error), `ServerNotReceiving` (Error), `TelemetryWriterNotAvailable` (Warning), `TelemetryWriterNotReady` (Warning), `MetricsNotInitialized` (Warning), `MetricsCheckWithoutApplicationData` (Error), `NoActivitySourceListeners` (Warning), `NoLoggerFactory` (Warning).

`ServerHealthController.CheckTelemetryWriter` is private (Approach). The skeleton's assignment in the constructor is the real one; AC5 is not deferred.

## Test files

- `F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs` (AC1–AC4)
- `F1Server.Tests/TelemetryWriterTests.cs` (new, AC5)

Existing test code that calls a changed signature: `F1Server.Tests/Processors/RecordingTelemetryWriter.cs` implements `ITelemetryWriter` and must add `IsConfigured` — Tester, step 5 (Approach). Its users (`CarStatusProcessorTests`, `LapDataProcessorTests`, `ServerHealthControllerTests`) need no change.

Files no unit test can cover: `F1ServerApp/conf/default.conf`, `F1ServerApp/Dockerfile`, `Dockerfile` — container configuration, verified by AC6–AC8 on built images; no coverage exclusion needed (not in the coverage report).

## Areas

- `docs/areas/web-api.md` (+30 words; 866 now): the `api/serverhealth` bullet names the InfluxDB export among the configured features — ready once InfluxDB answered the startup readiness check — and says a feature not configured is not checked.
- `docs/areas/observability.md` (+35 words; 1462 now): *InfluxDB export* gains a bullet: readiness is checked once at startup; until InfluxDB answered ready nothing is written and `api/serverhealth` answers `400` ([Web API](web-api.md)), also when InfluxDB becomes ready later (fact 3).
- `docs/areas/deployment.md` (+30 words; 1078 now): *Service image* declares one volume (`/var/f1-telemetry`); the `F1SERVER_PORT` row states the default `80`; *Proxying* gains a bullet: a service that refuses the connection answers `502`, one that does not answer in time `504`; *Limits and errors* says the `/api` and `/live` requests fail with those statuses.

## Documentation updates

All by the Dev, once the code is green, against that code:
- the three area documents as *Areas* says;
- `README.md`, *Web interface configuration*: the `F1SERVER_PORT` row states the default `80`.
- Release notes: the PR carries the `bug` release-notes label (CONTRIBUTING); not `breaking-change` — a deployment that relied on the `4811` default reached no service.

`docs/ARCHITECTURE.md`, `.squad/project.md` and `docs/UNIT_TESTS.md` (*Test doubles*: the `RecordingTelemetryWriter` line stays true): no change.

## Architecture check

No guarantee of `.squad/project.md` is touched: no schema, parser, version or `/live` change. Health stays a transport-only controller over `F1ServerApplicationData`; the web app proxy keeps its routes and headers.

## Security considerations

- [ ] Every byte or length limit on parsed input: no limits.
- [ ] Every exception that can reach a user-visible failure reason or message: none — the health endpoints keep their empty `200` and problem-details `400`; nginx's built-in error pages show the nginx version, as its `404` pages already do today (`server_tokens` unchanged).
- `api/serverhealth` stays anonymous and reports one bit; it now reports healthy in more configurations, revealing nothing new.
- The data-protection key ring is no longer on a declared volume; it protects no data (fact 9).

## Decision records

- none: each point is the fix the issue's expected behavior names; the rejected options stand above and in the PR description.

## Out of scope / follow-ups

- Proposed issue "InfluxDB readiness is only checked at startup": body — `TelemetryWriter.InitializeReadinessAsync` runs once (`TelemetryWriter.cs:85`); InfluxDB unreachable when the service starts leaves `IsReady` false, so nothing is written and `api/serverhealth` answers `400` until the service restarts. Expected: readiness is re-checked (on a failed write or periodically).

## Challenge notes

Devil's Advocate, mode `plan`, issue #723 (`/home/user/F1-Telemetry/specs/issue-723/plan.md`)

The plan holds up. I checked its claims against the code and found no major objections.

**Claims I confirmed myself:**
- **Health check:** the `IsReady` gate is at `F1Server.WebApi/Controllers/ServerHealthController.cs:99-119`. Metrics, tracing and logging already count as ready when not configured (`:141-145`, `:176-180`, `:208-212`).
- **Writer setup:** the `TelemetryWriter` constructor only creates the InfluxDB client and its two tasks when `Configuration.IsConfigured` (`F1Server.Telemetry/TelemetryWriter.cs:74-89`). `IsReady` is only set at `:121`. The write methods enqueue into an unbounded channel (`:67`, `:191-214`). That supports both the `IsConfigured` approach and rejecting "`IsReady` true when unconfigured".
- **Startup order:** `CheckTelemetry` runs before `new TelemetryClient(...)` (`F1Server/Program.cs:59-62`), and that constructor assigns the writer (`F1Server.Service/TelemetryClient.cs:80`). So setting `IsConfigured` once in the writer's constructor gives the final value.
- **Implementers of `ITelemetryWriter`:** only `TelemetryWriter` and `F1Server.Tests/Processors/RecordingTelemetryWriter.cs` (which has `IsReady => true` at `:38`). Nothing else breaks.
- **Data protection:** there is no data-protection, antiforgery, session, TempData or authentication use outside the tests. `WebHosting.cs:262` only calls `AddControllersWithViews`. Removing the `/root/.aspnet` volume is safe.
- **Leftover references:** `4811` and `50x` appear only in the two files being changed. `/root/.aspnet` is also in `docs/areas/deployment.md:35`, which the plan's *Areas* step updates.
- **nginx:** `proxy_intercept_errors` is not set in `F1ServerApp/conf/default.conf`, so the service's own 5xx responses already pass through. Removing `:51-55` only changes the errors nginx generates itself.
- **hadolint:** fact 12 is exact. I applied the planned lint fixes to scratch copies (the DL3059 merges, the DL3018 ignores, quoting `/p:Version`, `ENV F1SERVER_PORT=80`, removing the volume) and hadolint 2.14.0 reports nothing on either file (exit code 0).

**Minor objection:**
1. minor: `F1ServerApp/Dockerfile:8` (`ENV PATH /app/node_modules/.bin:$PATH`) uses the same legacy `ENV key value` form the plan fixes at `:52`. BuildKit warns about it (`LegacyKeyValueFormat`) during the *Image build check*. Why it is minor: hadolint does not flag it and it does not affect behavior. Instruction to the Code Officer: in step 7, also rewrite `:8` as `ENV PATH=/app/node_modules/.bin:$PATH`, so the changed file builds without that warning.
