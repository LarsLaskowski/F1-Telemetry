# Plan: Check the requested host against DNS rebinding

Source: Issue #824
Tier: security — adds a guard that decides which requests reach the anonymous API and hub.
Security areas touched: Anonymous Web API and `/live` hub

## Problem / root cause

Nothing checks the requested host. A page of `http://evil.example` whose name is rebound to the service or the web app
is same-origin for the browser: CORS never applies, it sends `POST` with a JSON content type past `CrossOriginPostFilter`,
and it reads the connection token `CrossOriginHubMiddleware` asks for. Only the `Host` header still names the foreign page.

The Product Manager decided: the check is opt-in (`log.md`, "B: Opt-in"). Without configuration nothing changes.

## Verified facts

ASP.NET Core was read at tag `v11.0.1`, `System.Uri` on the main branch of dotnet/runtime.

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | A rebound page passes the CORS list and the `POST` guard | `CrossOriginPostFilter.OnAuthorization` lets JSON pass, `CrossOriginRequest.HasUnlistedOrigin` looks at `Origin` only | confirmed |
| 2 | The web app's proxy passes the requested name to the service, without its port | `F1ServerApp/conf/default.conf`: `proxy_set_header Host $host`, on both proxied paths; v1.19.1 has it too | confirmed |
| 3 | The web app image itself serves only static files | `default.conf`: every location but `/api` and `/live` has a `root` and no proxy | confirmed |
| 4 | `WebApplication.CreateBuilder` already puts the host filter in front of the whole pipeline | `WebHost.ConfigureWebDefaultsWorker` registers `HostFilteringStartupFilter`, which calls `UseHostFiltering()` before the application's own middleware | confirmed |
| 5 | Its list comes from `HostFilteringOptions.AllowedHosts`; only when that is empty, a `PostConfigure` reads the `AllowedHosts` setting, else `*` | the same method, lines 260-269 | confirmed |
| 6 | The filter ignores the port and letter case; an unlisted host gets `400` with a short HTML body and one Information log line `The host '{Host}' does not match an allowed host.` | `HostFilteringMiddleware`, `HostString.MatchesAny`, `LoggerExtensions` | confirmed |
| 7 | `*`, `0.0.0.0` and `[::]` in the list switch the filter off; `*.x` matches subdomains | `MiddlewareConfigurationManager.IsTopLevelWildcard`, `HostString.MatchesAny` | confirmed |
| 8 | An empty or missing `Host` passes the filter by default | `HostFilteringOptions.AllowEmptyHosts` is `true`; a browser always sends the header | confirmed |
| 9 | `X-Forwarded-Host` plays no part | The filter reads `Host` only; no code here configures forwarded headers | confirmed |
| 10 | Both Docker health checks request `localhost` | `HEALTHCHECK` lines of `Dockerfile` and `F1ServerApp/Dockerfile`; the proxy passes it on (fact 2) | confirmed |
| 11 | `Uri.CheckHostName` accepts DNS names (underscore included), IPv4, and IPv6 with or without brackets; it returns `Unknown` for `*`, a port behind a name or bracketed address, a scheme, a path, user info and blanks | `Uri.CheckHostName`, `DomainNameHelper.IsValid` | confirmed |
| 12 | Records 0030 and 0031 are unreleased | The commit adding 0030 is not contained in `v1.19.1`, the newest tag of `git ls-remote --tags origin`; 0031 is newer | confirmed |
| 13 | The filter behaves over HTTP as facts 4 to 9 say | to verify: the HTTP tests of AC1 to AC3, by the Tester in step 6, once `AddRequestRules` is implemented | unverified |

## Acceptance criteria

"Local names" are `localhost`, `127.0.0.1` and `[::1]`.

- AC1: With `F1SERVER_ALLOWED_HOSTS` set to `f1.example.org`, a request whose `Host` is neither listed nor a local name
  (`evil.example`, `evil.example:8080`, `sub.f1.example.org`, `f1.example.org.evil.example`, `192.168.1.10`) answers
  `400` before a controller action or the hub runs: for a controller `POST` with a JSON content type and for
  `POST /live/negotiate`, also when `X-Forwarded-Host` holds a listed name.
- AC2: With the same value, a request for `f1.example.org` or a local name is not refused, whatever its port and letter
  case.
- AC3: With the variable unset, empty or without any entry (`" , ,"`), a request for any host is not refused.
- AC4: The variable is a comma-separated list. Entries are trimmed, blank ones skipped. An entry is a DNS name of ASCII
  characters, an IPv4 address, or an IPv6 address with or without brackets, which is kept in its shortest form in
  brackets (`fd00:0:0::1` becomes `[fd00::1]`). A list with at least one non-blank entry always contains the local names
  too.
- AC5: Every other entry is ignored and the others stay: `*`, `*.example.org`, `0.0.0.0`, `::`, `[::]`, `[0::0]`,
  `f1.example.org:8080`, `[::1]:80`, `https://f1.example.org`, `f1.example.org/path`, `user@f1.example.org`,
  `f1 example`, a name with a non-ASCII character. Each writes one line to the error output:
  `Host check: entry <n> of F1SERVER_ALLOWED_HOSTS is not a host name such as f1.example.org and is ignored`
  (`<n>` counts from 1, blank entries included; the value is not printed). If no valid entry is left, only the local
  names are accepted, never every host.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `WebHostingHostUnlistedHostIsRefused` (row per host, controller and hub), `WebHostingHostForwardedHostDoesNotReplaceHost` | `F1Server.Tests/WebApi/WebHostingHostTests.cs` |
| AC2 | `WebHostingHostAcceptedHostIsAnswered` (row per host) | `F1Server.Tests/WebApi/WebHostingHostTests.cs` |
| AC3 | `WebHostingHostWithoutListEveryHostIsAnswered` (row per value); `AllowedHostSettingsReadUnsetVariableAcceptsEveryHost` | `F1Server.Tests/WebApi/WebHostingHostTests.cs`, `F1Server.Tests/WebApi/AllowedHostSettingsTests.cs` |
| AC4 | `AllowedHostSettingsReadValidEntriesAreNormalized` | `F1Server.Tests/WebApi/AllowedHostSettingsTests.cs` |
| AC5 | `AllowedHostSettingsReadInvalidEntryIsReportedAndIgnored` (row per entry), `AllowedHostSettingsReadOnlyInvalidEntriesKeepsLocalNames`; `WebHostingHostOnlyInvalidEntriesRefuseForeignHost` over HTTP | `F1Server.Tests/WebApi/AllowedHostSettingsTests.cs`, `F1Server.Tests/WebApi/WebHostingHostTests.cs` |

Notes for the Tester:

- The HTTP tests build a `WebApplication` as `WebHostingCorsTests.CreateCorsWebApplication` does, but register through
  `WebHosting.AddRequestRules` with a service provider holding both settings, read from stub variables, so the way
  from the variable to the filter is tested. They send `Host` through `HttpRequestMessage.Headers.Host`.
- `POST /live/negotiate` answers `200` when it is not refused. `POST api/Championship/AddToChampionship/0` answers `400`
  in both cases: only the body `Invalid session` proves that the action ran, so a refused request asserts its absence.
- Rows that only one guard rejects: `0.0.0.0` and `[::]` (the any-address test), the non-ASCII name (the ASCII test),
  `f1.example.org:8080` (`CheckHostName`). A non-ASCII character is built at run time, `(char)0xFC`.

## Approach

1. **Shared list reader.** `CrossOriginSettings.Read` already splits, trims, counts and reports; the new settings need the
   same. The loop moves into `VariableEntryReader.Read`, which calls `normalizeEntry` for each non-blank trimmed entry
   (`null` means invalid) and `reportInvalidEntry` with the position counted from 1. `CrossOriginSettings` uses it with
   unchanged behavior and message; its private `TryGetOrigin` becomes a method that returns the origin or `null`.
2. **`AllowedHostSettings`** reads the variable. `AllowedHosts` is empty when the variable has no non-blank entry; otherwise
   it holds the local names followed by the valid entries, also when every entry was invalid. An entry is normalized in
   this order: a non-ASCII character makes it invalid; `Uri.CheckHostName` decides the kind (`Unknown` and `Basic` are
   invalid); an address is parsed with `IPAddress.TryParse`, is invalid when it equals `IPAddress.Any` or
   `IPAddress.IPv6Any`, and is kept as the parsed address, IPv6 in brackets; a DNS name is kept as written.
3. **`WebHosting.AddRequestRules`** calls the existing `AddCrossOriginRules` with the same argument as today and, only when
   `AllowedHosts` is not empty, `builder.Services.Configure<HostFilteringOptions>` to set `AllowedHosts`. With an empty
   list the options stay untouched, so the framework's own `AllowedHosts` setting works as before (fact 5). Nothing is
   added to the pipeline: the filter already runs first (fact 4), in front of static files, Swagger, CORS and the hub.
4. `StartWebHosting` replaces its `AddCrossOriginRules(…)` line with `AddRequestRules(builder, serviceProvider);`, so the
   method gains no line (RH2008).
5. `Program.StartupServiceProvider` registers `AllowedHostSettings.Read(Environment.GetEnvironmentVariable, Console.Error)`
   as a singleton, beside `CrossOriginSettings`.

New user-visible output: the error line of AC5, nothing else. nginx, the web app and both Dockerfiles stay unchanged; the
variable has no `ENV` default, as `F1SERVER_ALLOWED_ORIGINS` has none.

Early draft PR: no

## Options considered

1. **Opt-in list, checked by the framework's host filter** — chosen; the default is the Product Manager's decision.
2. **Checked by default with IP addresses and local names accepted** — protects everyone, but breaks installations opened
   under a public or router name; rejected by the Product Manager.
3. **Only document ASP.NET Core's `AllowedHosts`** — no code, but forgetting `localhost` breaks both health checks, `*` and
   `0.0.0.0` silently disable it, and wrong entries are not reported.
4. **A middleware of our own** — own status and log text, but repeats a maintained security control.
5. **A second list in the web app image** (the issue's wording) — nginx itself serves only public static files (fact 3) and
   the service sees the requested name through it (fact 2), so a second list adds no protection.
6. **Subdomain wildcards in the list** — supported by the filter, but nobody asked, and `F1SERVER_ALLOWED_ORIGINS` refuses
   them as well.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.WebApi | `Core/VariableEntryReader.cs` | new |
| F1Server.WebApi | `Core/AllowedHostSettings.cs` | new |
| F1Server.WebApi | `Core/CrossOriginSettings.cs` | uses the shared reader, behavior unchanged |
| F1Server.WebApi | `WebHosting.cs` | `AddRequestRules` and its call |
| F1Server | `Program.cs` | one registration |

The three existing files passed the *Analyzer gate* in #825 (`CrossOriginSettings.cs`), #836 (`Program.cs`) and #838
(`WebHosting.cs`), so no older diagnostic is expected. No package, project or Dockerfile change.

## Signatures (for the Dev's skeleton)

- `internal static class VariableEntryReader` in `F1Server.WebApi.Core`
- `internal static List<string> Read(string? value, Func<string, string?> normalizeEntry, Action<int> reportInvalidEntry)` in `VariableEntryReader`
- `public sealed class AllowedHostSettings` in `F1Server.WebApi.Core`, constructor private
- `public static AllowedHostSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)`
- `public IReadOnlyList<string> AllowedHosts { get; }`
- `internal static void AddRequestRules(WebApplicationBuilder builder, IServiceProvider serviceProvider)` in `WebHosting`

In the skeleton nothing calls the new members: `CrossOriginSettings`, `StartWebHosting` and `Program.cs` change only in mode
`implement`, so every existing test keeps passing.

## Test files

New: `AllowedHostSettingsTests.cs` and `WebHostingHostTests.cs` in `F1Server.Tests/WebApi/`. `VariableEntryReader` is covered
through both settings' tests.

Existing test code that calls a changed signature: none. `CrossOriginSettingsTests` and `WebHostingCorsTests` stay unchanged
and pin the refactored reader and the cross-origin rules.

Files no unit test can cover: none new; `WebHosting.cs` and `Program.cs` are already excluded from coverage, and the HTTP
tests still exercise `AddRequestRules`.

## Areas

- `docs/areas/web-api.md (+230 words)`: new section *Accepted host names* after *Cross-origin access*; the changes are
  listed below.
- `docs/areas/deployment.md (+45 words)`: under *Proxying*, that the requested host reaches the service this way, so its
  host check covers the web app's `/api` and `/live`, while the web app's own files are served for any host.

## Documentation updates

All by the Dev, after the code:

- `docs/areas/web-api.md`:
  - *Accepted host names*: the variable, its format, invalid entries with the error line, the local names, port and letter
    case, the default that accepts every host, and which name to list: the one the service receives. That is the name in
    the browser's address bar, also for `F1SERVER_URL`, unless a proxy in front replaces the host. A name in another form
    (a trailing dot) counts as another name; an international name is listed in its punycode form.
  - What it does not stop: a client outside a browser, a request without a `Host`, and a foreign name hidden by a proxy that
    replaces the host.
  - *Cross-origin access*, last bullet: DNS rebinding passes unless the host names are listed, with a link.
  - *No authentication*: the sentence naming the rules that limit web pages also names the host check.
  - *Limits and errors*: the `400` with a short HTML body. *Scope* and *Related decisions* (0032).
- `docs/areas/deployment.md`: as above.
- `docs/areas/README.md`: the *Web API* scope cell gains "accepted host names".
- `README.md`: a row `F1SERVER_ALLOWED_HOSTS` after `F1SERVER_ALLOWED_ORIGINS`, which recommends setting it and names the
  link.
- `docs/ARCHITECTURE.md`, *Web API & real-time updates*: the paragraph that lists the CORS allow-list and both guards gains
  the optional host check with a link to 0032.
- `AGENTS.md` and `.github/copilot-instructions.md`, identically, one bullet after the `/live` one in *Web API and hosting*:
  `F1SERVER_ALLOWED_HOSTS` is an opt-in list, so no code may rely on the host check being active.
- `.squad/project.md (+12 words)`: `F1Server.WebApi/Core/AllowedHostSettings.cs` in the entry "Anonymous Web API and `/live`
  hub" and in the list of `F1SERVER_*` reads, `WebApi/AllowedHostSettingsTests.cs` in the list of tests. The Dev reports
  the text, the orchestrator writes it.

The `docker-compose` example stays as it is. The change breaks no installation: no `breaking-change` label.

## Architecture check

The API and the hub stay anonymous and `/live` keeps broadcasting to every client; no guarantee of `.squad/project.md`
changes. The verb rule and the cross-origin rules stay and are complemented.

## Security considerations

- [x] Byte or length limits on parsed input: no limits; the variable is the operator's input, and Kestrel bounds and
  validates the `Host` header.
- [x] Exceptions that reach a user-visible message: none. An invalid entry is reported by its position, since a URL may
  hold credentials.
- The forms that would switch the filter off (fact 7) cannot reach it: `*` fails `CheckHostName`, and every spelling of an
  any-address (`0.0.0.0`, `::`, `[0::0]`) is caught after parsing. The ASCII rule keeps out a character that the framework's
  punycode conversion could turn into one of them.
- A set variable fails closed: with only invalid entries the local names remain, never an empty list, which the framework
  would read as `*` (fact 5).
- The local names are safe to accept: a rebound page sends its own name. IP addresses are not accepted by default; an
  operator who opens the service by address lists it.
- Accepted: a missing `Host` passes (fact 8), since no browser omits it. The framework logs the refused host at Information
  level.

## Decision records

- `docs/decisions/0032-accepted-host-names-are-an-opt-in-list.md` (Proposed)
- `0030` and `0031` (unreleased): the consequence on DNS rebinding links 0032.

## Out of scope / follow-ups

- Issue #756 stays separate and cannot rely on this check (record 0032).

## Challenge notes

Plan challenge for issue #824 (`/home/user/F1-Telemetry/specs/issue-824/plan.md`, head 0a32ff0): the approach holds up. I have three minor objections and no major one.

**Read and confirmed**
I read the repository code, and ASP.NET Core at `v11.0.1`. For `System.Uri` and nginx I read the main branches. Nothing was built or run, because there is no SDK here.
- **Facts 1 to 8 and 11 hold.** This covers the filter's position in the pipeline, the `PostConfigure` fallback to `*`, port and case handling, the wildcard forms and `CheckHostName`.
- **No other caller of the API is affected.** Both health checks use `localhost`. `F1ReplayClient`, `F1PacketTester` and `F1SessionFolderRename` make no HTTP calls to the API.
- **One list is enough.** nginx passes `$host` on both proxied paths and serves only static files itself, so not adding a second list to the web app image is justified.
- **Tier `security` is right.** "No change" is not an option after the Product Manager's decision.

**Objections**

1. **minor: the planned text on which name to list is wrong for `F1SERVER_URL`.**
   - The plan (*Documentation updates*, *Accepted host names*) says to list "the name in the browser's address bar, also for `F1SERVER_URL`".
   - With `F1SERVER_URL` set, the browser calls the service directly under that URL (`F1ServerApp/src/assets/env.template.js`: `apiUrl = "${F1SERVER_URL}/"`; `docs/areas/web-app.md`, *Addresses and server connection*). The service then receives the host of `F1SERVER_URL`, while the address bar shows the web app's host. An operator who follows the sentence gets `400` on every call.
   - Instruction for the Dev: in `docs/areas/web-api.md` and the `README.md` row write "List the host name the browser sends its API calls to: the web app's name in the address bar or, when `F1SERVER_URL` is set, the host of that URL, unless a proxy in front replaces the host. `F1SERVER_ALLOWED_ORIGINS` then still names the web app's origin." Also say that any other client that calls the service by container name or IP address (a monitor, a script) needs that name listed too.
   - It is minor because only the documentation wording changes, not the design.

2. **minor: no planned test notices when `StartWebHosting` never applies the check.**
   - The Tester notes say "the way from the variable to the filter is tested". The HTTP tests build their own `WebApplication` and call `WebHosting.AddRequestRules` themselves.
   - No test calls the real `StartWebHosting` (`F1Server.WebApi/WebHosting.cs:311`) or `Program.StartupServiceProvider` (private, `F1Server/Program.cs:401`). Both files are in `COVERAGE_EXCLUDES`, so the *Coverage gate* stays silent as well.
   - If line 341 keeps calling `AddCrossOriginRules`, every AC test passes and a configured list protects nothing, without any message.
   - Instruction for the Dev: `AddRequestRules` reads `AllowedHostSettings` with `GetRequiredService`, so a missing registration fails instead of leaving the check off.
   - Instruction for the Reviewer: confirm in the diff that `StartWebHosting` calls `AddRequestRules(builder, serviceProvider)` in place of the old line, and that `Program.cs` registers `AllowedHostSettings`. Do not take the green tests as proof of either.
   - It is minor because the plan already prescribes both edits; only the check on them is missing.

3. **minor: the trailing-dot sentence is true only for direct access.**
   - The plan wants to document that "a name in another form (a trailing dot) counts as another name". nginx removes a trailing dot when it builds `$host` (`ngx_http_validate_host`: `if (dot_pos == host_len - 1) host_len--`).
   - Through the web app, `f1.example.org.` therefore arrives as `f1.example.org` and is accepted. An entry written `f1.example.org.` passes AC4 but never matches there.
   - Instruction for the Dev: write "List names without a trailing dot. Called directly, the service treats a name with one as another name; the web app's proxy removes it." No code or criterion changes.
   - It is minor because it affects one sentence about a rare form of the name, and nothing is wrongly let through.
