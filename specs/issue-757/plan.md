# Plan: Restrict cross-origin access to the configured web app origin

Source: Issue #757
Tier: security — replaces the CORS policy with an allow-list and adds a guard that refuses cross-site `POST` requests.
Security areas touched: Anonymous Web API and `/live` hub

## Problem / root cause

`WebHosting.AddCorsPolicy` (`F1Server.WebApi/WebHosting.cs:63-69`) registers `AllowAnyOrigin`, `AllowAnyMethod` and
`AllowAnyHeader`, applied to every endpoint by `UseCors` (line 360). A web page of any origin therefore gets every
preflight granted and can read every answer.

Limiting the policy alone leaves one endpoint the issue names open: `POST api/Championship/AddToChampionship/{sessionId}`
has no body, so a browser sends it without a preflight and the service executes it, directly or through the web app's
nginx proxy; CORS only hides the answer.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The issue's lines `WebHosting.cs:302-305` hold the policy | Only the location is off: lines 63-69 on the head | refuted |
| 2 | Any page can create championships, assign sessions and delete a session with a known code | `[HttpPost]`/`[HttpDelete]` actions in `ChampionshipController.cs:103,176` and `SessionsController.cs:308`, all under the any-origin policy; only `TracksController.DeleteTrackShape` has `[DisableCors]` | confirmed |
| 3 | A CORS policy does not stop a `POST` without a preflight | Probe on ASP.NET Core 11: a `POST` with an unlisted `Origin` ran the action (200, no `Access-Control-Allow-Origin`) | confirmed |
| 4 | `CreateChampionship` (`[FromBody]`) and both `DELETE` actions need a preflight cross-origin | JSON content type and `DELETE` are not CORS-safelisted (Fetch standard, by reading) | confirmed |
| 5 | The web app sends `application/json` with every `POST` to a controller | `sessions.component.ts:228` posts `{}` (Angular serializes an object as JSON), `createchampionship.component.ts` sets the header | confirmed |
| 6 | The service cannot recognize its own web app by `Host` | `F1ServerApp/conf` passes `Host $host`, which has no port | confirmed |
| 7 | A SignalR negotiate is a `POST` that may carry `text/plain`; an MVC filter does not see hub requests | Probe: with a global MVC filter refusing every non-JSON `POST`, `/live/negotiate` still answered 200 | confirmed |
| 8 | CORS does not apply to WebSockets | Probe: `/live` accepted a WebSocket with a foreign `Origin` under an empty policy | confirmed |
| 9 | `LiveSessionDataUpdated` on `/live` carries `sessionGameId`, the running session's code | `LiveSessionDataViewData.cs:20`, `docs/areas/live-session.md` | confirmed |
| 10 | `HasJsonContentType()` is false for a missing or empty type, `text/plain`, `text/plain; a=application/json`, `text/plain, application/json`, form and multipart types and `text/json`; true for `application/json` in any case, with a charset, and `+json` types | Probe | confirmed |
| 11 | `CorsPolicy.IsOriginAllowed` compares exactly, is false for an empty policy, and `WithOrigins` turns an IDN host into punycode | Probe | confirmed |
| 12 | A `StatusCodeResult(403)` set by an authorization filter answers problem details for an `[ApiController]` | Probe | confirmed |
| 13 | The development build calls `http://localhost:4812/` from `http://localhost:4810` or `http://127.0.0.1:4810` | `docs/areas/web-app.md`, `F1ServerApp/package.json`, `F1ServerApp/README.md` | confirmed |
| 14 | Records 0011 and 0022 are unreleased | Dated 2026-12-10 and 2026-12-11; the newest tag `v1.19.1` is of 2026-12-02 | confirmed |

## Acceptance criteria

- AC1: For an origin listed in `F1SERVER_ALLOWED_ORIGINS`, a preflight for a `GET`, `POST` or `DELETE` of a controller
  endpoint answers with `Access-Control-Allow-Origin` holding exactly that origin, never `*`.
- AC2: For an origin that is not listed, the same preflights carry no `Access-Control-Allow-Origin`; with the variable
  unset or blank that holds for every origin.
- AC3: A `POST` to a controller with an unlisted `Origin` (also `null`) and no JSON content type (none, `text/plain`,
  `text/plain; a=application/json`, `application/x-www-form-urlencoded`, `multipart/form-data`) answers `403` and the
  action does not run.
- AC4: A `POST` to a controller reaches the action when it has no `Origin`, a listed `Origin`, or an unlisted `Origin`
  with `application/json` (also with a charset). `GET` and `DELETE` with an unlisted `Origin` and no content type
  (the web app behind its proxy) and a `/live/negotiate` `POST` with an unlisted `Origin` are not refused.
- AC5: `F1SERVER_ALLOWED_ORIGINS` is a comma-separated list. Entries are trimmed, blank ones skipped; an entry is
  accepted when it is an absolute `http` or `https` URL without user info, path other than `/`, query and fragment, and
  is stored as lower-case scheme and host with the port only when it is not the default one. Every other entry (`*`,
  `null`, `f1.example.org`, `f1.example.org:8080`, `https://*.example.org`, `ftp://h`, `https://h/path`, …) is ignored,
  the others stay, and one line is written to the error output:
  `Cross-origin access: entry <n> of F1SERVER_ALLOWED_ORIGINS is not an origin such as https://f1.example.org and is ignored`
  (`<n>` counts from 1, blank entries included; the value is not printed).
- AC6: In Development `http://localhost:4810`, `http://127.0.0.1:4810` and `http://localhost:4812` are allowed in
  addition to the listed origins, outside Development only the listed ones.
- AC7: A preflight for deleting a track shape gets no `Access-Control-Allow-Origin`, also for a listed origin.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `WebHostingCorsPreflightListedOriginIsAllowed` (row per method) | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC2 | `WebHostingCorsPreflightUnlistedOriginIsNotAllowed`, `WebHostingCorsPreflightWithoutConfiguredOriginsAllowsNoOrigin` | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC3 | `CrossOriginPostFilterUnlistedOriginWithoutJsonIsForbidden` (row per content type and origin); `WebHostingCorsBodylessPostFromUnlistedOriginIsForbidden` over HTTP | `F1Server.Tests/WebApi/CrossOriginPostFilterTests.cs`, `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC4 | `CrossOriginPostFilterPermittedRequestIsNotRefused` (row per case); `WebHostingCorsJsonPostFromUnlistedOriginReachesAction`, `WebHostingCorsHubNegotiateFromUnlistedOriginIsAnswered` over HTTP | `F1Server.Tests/WebApi/CrossOriginPostFilterTests.cs`, `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC5 | `CrossOriginSettingsReadValidEntriesAreNormalized`, `CrossOriginSettingsReadInvalidEntryIsReportedAndIgnored`, `CrossOriginSettingsReadUnsetVariableAllowsNoOrigin` | `F1Server.Tests/WebApi/CrossOriginSettingsTests.cs` |
| AC6 | `CrossOriginSettingsGetAllowedOriginsDevelopmentAddsLocalOrigins`, `CrossOriginSettingsGetAllowedOriginsOutsideDevelopmentReturnsConfiguredOnly` | `F1Server.Tests/WebApi/CrossOriginSettingsTests.cs` |
| AC7 | `WebHostingCorsPreflightForTrackShapeDeleteAllowsNoOrigin` (moved; rows: listed and unlisted origin) | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |

HTTP tests of the guard use `AddToChampionship/0`: `400` `Invalid session` proves the action ran, `403` that it did not.

## Approach

1. `CrossOriginSettings` reads and validates the variable, after the pattern of `ObservabilitySettings.Read`. Parsing by
   `Uri.TryCreate`, then the checks of AC5 on scheme, `UserInfo`, `PathAndQuery` (exactly `/`) and `Fragment`; the
   stored form is `GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)`.
2. `Program.StartupServiceProvider` registers `CrossOriginSettings.Read(Environment.GetEnvironmentVariable,
   Console.Error)` as a singleton.
3. `WebHosting.AddCorsPolicy` becomes `AddCrossOriginRules`. It builds one `CorsPolicy` (`WithOrigins`, any method, any
   header, no credentials), registers it under `CorsPolicyName`, and adds `new CrossOriginPostFilter(policy)` to the
   global filters through `services.Configure<MvcOptions>(…)`, so policy and guard share one list and one comparison.
   `StartWebHosting` replaces its one call line and gains no line:
   `AddCrossOriginRules(builder.Services, serviceProvider.GetRequiredService<CrossOriginSettings>().GetAllowedOrigins(builder.Environment.IsDevelopment()));`
4. `CrossOriginPostFilter` is an `IAuthorizationFilter`, so it runs before model binding. It sets `StatusCodeResult(403)`
   when the method is `POST`, an `Origin` header is present, `IsOriginAllowed` is false for it and
   `HasJsonContentType()` is false. Several `Origin` values are joined and match nothing: refused. Other verbs need no
   check, since a browser always sends a preflight for `PUT`, `PATCH` and `DELETE`.
5. The S5122 suppression with its comment in `GlobalSuppressions.cs` is removed; its reason no longer holds.

`[DisableCors]` on `TracksController.DeleteTrackShape` stays. The web app and nginx stay unchanged.

Early draft PR: no

## Options considered

1. **Allow-list, empty by default, plus the `POST` guard** — chosen.
2. **Allow-list only** (the issue's wording) — leaves the assignment of a session open (fact 3).
3. **Any origin while nothing is configured** — no upgrade break, but the default stays open and #756 could not rely on it.
4. **Refuse every unlisted `Origin` that is not the request's host** — covers `/live`, but breaks the web app behind a
   proxy that replaces the host (fact 6).
5. **`PUT` for the assignment** — breaks existing clients, protects no later `POST`.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.WebApi | `Core/CrossOriginSettings.cs` | new |
| F1Server.WebApi | `Core/CrossOriginPostFilter.cs` | new |
| F1Server.WebApi | `WebHosting.cs` | policy and its call |
| F1Server | `Program.cs` | one registration |
| — | `GlobalSuppressions.cs` | S5122 entry and comment removed |

A Release build of the head with an error log listed no diagnostic in the existing C# files above or in
`WebHostingTests.cs`.

No package, project file or Dockerfile changes; the variable has no `ENV` default, unset is the default.

## Signatures (for the Dev's skeleton)

- `public sealed class CrossOriginSettings` in `F1Server.WebApi.Core`, constructor private
- `public static CrossOriginSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)`
- `public IReadOnlyList<string> GetAllowedOrigins(bool isDevelopment)`
- `internal sealed class CrossOriginPostFilter : IAuthorizationFilter` in `F1Server.WebApi.Core`
- `public CrossOriginPostFilter(CorsPolicy policy)`
- `public void OnAuthorization(AuthorizationFilterContext context)`
- `internal static void AddCrossOriginRules(IServiceCollection services, IReadOnlyList<string> allowedOrigins)` in `WebHosting`

Deleted: `WebHosting.AddCorsPolicy(IServiceCollection)`.

In the skeleton `AddCrossOriginRules` keeps the any-origin body instead of throwing, since an existing test that passes
today calls it; the registration in `Program.cs` and the suppression's removal come in mode `implement`.

## Test files

New: `WebHostingCorsTests.cs`, `CrossOriginPostFilterTests.cs`, `CrossOriginSettingsTests.cs` in `F1Server.Tests/WebApi/`.

Call site of the changed signature: `WebHostingTests.CreateCorsWebApplication`. The Dev adapts it in step 4 (an empty
list). In step 5 the Tester moves it with `SendTrackShapePreflightAsync`, `ForeignOrigin` and the delete preflight test
into `WebHostingCorsTests.cs`, adding the services `ChampionshipController` and the hub need, and drops
`WebHostingCorsPreflightForTrackShapeGetAllowsAnyOrigin`, whose expectation this change reverses (AC1 replaces it).

`WebHosting.cs` and `Program.cs` are already excluded from coverage; the tests above still exercise
`AddCrossOriginRules`. No new exclusion.

## Areas

- `docs/areas/web-api.md (+220 words)`: *Cross-origin access* rewritten (the variable, its format and invalid entries,
  the empty default, the Development origins, the refused `POST`, what stays open: `/live` over WebSocket, DNS
  rebinding, clients outside a browser), *No authentication* (its last sentence on the any-origin policy), *Limits and
  errors* (the `403`), *Related decisions* (0030).
- `docs/areas/deployment.md (+40 words)`: the `F1SERVER_URL` bullet, "the service allows such cross-origin calls",
  becomes: only when the web app's origin is listed in `F1SERVER_ALLOWED_ORIGINS` of the service.
- `docs/areas/championships-statistics.md (+25 words)`: `AddToChampionship` in *Limits and errors* gets the `403`, as a link.

## Documentation updates

All by the Dev, after the code:

- the three area documents above.
- `README.md`: a row `F1SERVER_ALLOWED_ORIGINS` under *Service configuration*; the `F1SERVER_URL` row says that the web
  app's origin then has to be listed there.
- `docs/ARCHITECTURE.md`, *Web API & real-time updates*: "that verb discipline is the actual safety net" gains the
  allow-list and the `POST` guard, with a link to record 0030.
- `AGENTS.md` and `.github/copilot-instructions.md`, identically, in the CORS bullet of *Web API and hosting*: allowed
  origins come only from `F1SERVER_ALLOWED_ORIGINS`, and the web app sends JSON with every `POST`.
- `.squad/project.md (+15 words)`: the entry "Anonymous Web API and `/live` hub" also names
  `F1Server.WebApi/Core/CrossOriginSettings.cs` and `CrossOriginPostFilter.cs`. The Dev reports the text, the
  orchestrator writes it.

`docs/areas/track-shapes.md` stays true. The pull request carries `breaking-change` and says in its description that a
deployment with `F1SERVER_URL` has to set the new variable.

## Architecture check

The API and the hub stay anonymous and `/live` keeps broadcasting to every client; no guarantee of `.squad/project.md`
changes. The verb rule stays and is complemented.

## Security considerations

- [x] Byte or length limits on parsed input: no limits; the variable is the operator's input.
- [x] Exceptions that reach a user-visible message: none. An invalid entry is reported by its position, since a URL may
  hold credentials.
- The guard fails closed: a missing, unparsable or combined content type counts as not JSON.
- Accepted and stated in record 0030: `/live` over WebSocket, DNS rebinding, and a cross-site `GET api/LiveSession`,
  which only starts the polling.

## Decision records

- `docs/decisions/0030-cross-origin-access-is-an-allow-list.md` (Proposed)
- `0011` and `0022` (unreleased): one phrase each, since the any-origin policy they mention is replaced.

## Out of scope / follow-ups

- Issue: refuse `/live` connections from web pages of other origins (facts 8 and 9).
- Issue: check the requested host against DNS rebinding.
- Issue #756 stays separate.

## Challenge notes

Plan challenge for issue #757 (mode plan, head 081d9bf). The plan holds up: no major objection. I checked its root cause, scope, tier and design against the code and found nothing that would build the wrong thing.

**What I checked**
- **Bodyless `POST`:** `AddToChampionship` has no body parameter and is the only such `POST`. The other `POST` is `[FromBody]`, and both `DELETE` actions need a preflight. The guard is therefore needed, because an allow-list alone leaves one endpoint the issue names open.
- **Web app:** all of its `POST` calls to controllers send JSON. `addToChampionship` already posted `{}` in v1.19.1, so record 0030's "also in an older version" holds.
- **SignalR:** the client uses `withCredentials: false` (`signalr.service.ts:154`), so a policy without credentials is enough for `F1SERVER_URL` deployments.
- **AC5 parsing:** I probed the parsing rules on .NET 11. Every entry AC5 names was handled as it says; I did not try `ftp://h`.
- **HTTP test marker:** `AddSessionToChampionshipAsync(0)` returns `InvalidSession` before any database access (`ChampionshipService.cs:231-234`), so `AddToChampionship/0` is a sound marker.

**Minor objections (as instructions)**

1. **Skeleton does not build as described (Dev, step 4).**
   - The plan keeps the any-origin body under the new name `AddCrossOriginRules` and removes the S5122 suppression only in mode `implement`. That suppression targets `WebHosting.AddCorsPolicy(IServiceCollection)` by signature (`GlobalSuppressions.cs`), so it stops matching once the method is renamed.
   - I renamed the method in a scratch copy (name only, the parameter list unchanged) and ran a Release build of `F1Server.WebApi`. It failed with `WebHosting.cs(66,64): error S5122: Restrict this CORS policy to trusted origins`.
   - S5122 is not among the ids `.squad/stack.md` (*Skeleton*) allows in a pragma.
   - Instruction: in the skeleton, change the existing suppression's `Target` to the new signature `AddCrossOriginRules(IServiceCollection, IReadOnlyList<string>)`. Report it as a deviation, and delete the entry with its comment in mode `implement` as planned.
   - Minor because it is a one-line fix in a file the plan already changes.

2. **No criterion covers the hub's preflight for a listed origin (Tester).**
   - AC1 and AC2 cover only controller endpoints. With `F1SERVER_URL` set, the web app also negotiates `/live` cross-origin, and that has to keep working for a listed origin.
   - Instruction: add a `/live/negotiate` `POST` preflight row to `WebHostingCorsPreflightListedOriginIsAllowed` (header holds the listed origin) and to `WebHostingCorsPreflightUnlistedOriginIsNotAllowed` (no header). The plan's test host already gets the services the hub needs.
   - Minor because `UseCors` applies the same policy to the hub, so the code as planned should pass.

3. **`F1SERVER_URL` is not the only setup that breaks (Dev: documentation, orchestrator: PR description).**
   - A web app built with `npm run build` and hosted outside the image takes its API address from `assets/env.js`, default `http://localhost/` (`docs/areas/web-app.md`, *Addresses and server connection*; `F1ServerApp/src/assets/env.js`). It calls cross-origin without `F1SERVER_URL` being involved.
   - `npm start` always calls `http://localhost:4812/` (`F1ServerApp/src/main.ts`). It now works only if the service runs in Development or lists the dev origin, for example not against a service container published on port 4812.
   - Instruction: in `docs/areas/web-api.md` and the PR description, state the condition as "whenever the browser calls the service under another origin than the web app's, for example with `F1SERVER_URL` set". Add one sentence with a link to `docs/areas/web-app.md`, at the production and development build bullets.
   - Minor because it changes wording only.

4. **Integration-surface entry goes stale (Dev reports the text, orchestrator writes it).**
   - `.squad/project.md` (*Integration surface*, "A new or changed configuration option") lists where `F1SERVER_*` variables are read and which tests pin that. The plan updates only the *Security areas* entry of that file.
   - Instruction: also add `F1Server.WebApi/Core/CrossOriginSettings.cs` and `F1Server.Tests/WebApi/CrossOriginSettingsTests.cs` to that list, within the file's word limits.
   - The same list names the `docker-compose` example in `README.md`. It needs no change, because it uses the proxy and sets no `F1SERVER_URL`.
   - Minor because it is a pointer in a document.
