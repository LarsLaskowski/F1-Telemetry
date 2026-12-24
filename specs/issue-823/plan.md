# Plan: Refuse /live connections from web pages of other origins

Source: Issue #823
Tier: security — adds a guard that decides which web pages may open the anonymous `/live` hub.
Security areas touched: Anonymous Web API and `/live` hub

## Problem / root cause

`WebHosting.StartWebHosting` maps `LiveSessionHub` with `MapHub` behind `UseCors`. CORS only withholds response headers,
which a browser does not check for a WebSocket. SignalR creates a new connection for a WebSocket request without a
connection token (`id` in the query), so a foreign page connects in one step, never reading a response CORS protects.
`CrossOriginPostFilter` is an MVC filter and never sees the hub.

## Verified facts

Framework source read: dotnet/aspnetcore tag `v11.0.1`, the installed runtime.

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | A WebSocket without `id` gets a new connection; an empty `id` counts as missing | `HttpConnectionDispatcher.GetOrCreateConnectionAsync`: `StringValues.IsNullOrEmpty(Query["id"])` → `CreateConnection` | confirmed |
| 2 | Server-sent events, long polling and sends need an existing connection: 400 without `id`, 404 with an unknown one | `HttpConnectionDispatcher.GetConnectionAsync` | confirmed |
| 3 | The token is 128 random bits, separate from the connection id from negotiate version 1 on | `HttpConnectionManager.CreateConnection`, `MakeNewConnectionId` (`RandomNumberGenerator`) | confirmed |
| 4 | The web app always negotiates and passes the token as `id`, on reconnects too | `signalr.service.ts` `createConnection` sets only `withCredentials`; `HttpConnection.ts` of `@microsoft/signalr` 11.0.0 (`_createConnectUrl`) | confirmed |
| 5 | No earlier web app version skipped the negotiation | `git log --all -S"skipNegotiation" -- F1ServerApp` finds no commit | confirmed |
| 6 | The proxy cannot reveal the web app's origin (the issue's claim) | `F1ServerApp/conf/default.conf`: `Host $host` has no port, `X-Forwarded-Host $server_name` is no client value | confirmed |
| 7 | An unlisted origin gets no `Access-Control-Allow-Origin`, so its page cannot read the token | `WebHosting.AddCrossOriginRules` allows listed origins only | confirmed |
| 8 | Browsers send `Origin` with every WebSocket handshake | WHATWG Fetch, appending `Origin`: request mode `websocket` always appends it | confirmed |
| 9 | Browsers omit `Sec-Fetch-Site` on plain HTTP to a network address | W3C Fetch Metadata: returns when the URL is not potentially trustworthy | confirmed |
| 10 | .NET 11's automatic CSRF middleware does not cover the hub | `CsrfProtectionMiddleware` skips endpoints without `IAntiforgeryMetadata`, `DefaultCsrfProtection` allows `GET` | confirmed |
| 11 | `HubMetadata` is on every hub endpoint, `NegotiateMetadata` on the negotiation only | `HubEndpointRouteBuilderExtensions.MapHub`, `ConnectionEndpointRouteBuilderExtensions.MapConnections` | confirmed |
| 12 | `HttpContext.WebSockets.IsWebSocketRequest` is false in a middleware before the hub endpoint | `MapConnections` calls `UseWebSockets` inside the endpoint's own pipeline; `DefaultWebSocketManager` needs its feature | confirmed |

## Acceptance criteria

- AC1: A request to the `/live` hub without a connection token (`id` missing or empty) whose `Origin` is not allowed,
  `null` included, is answered `403` and opens no connection.
- AC2: A WebSocket with the token of a negotiation connects although its `Origin` is neither allowed nor the requested
  host, which is how the web app arrives through its proxy.
- AC3: The answer to a hub negotiation of an origin that is not allowed carries no `Access-Control-Allow-Origin`.
- AC4: A WebSocket without a token connects when it has no `Origin` or an allowed one.
- AC5: The new rule refuses neither the hub's negotiation nor a request to any other endpoint or to none.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `CrossOriginHubMiddlewareUnlistedOriginWithoutTokenIsForbidden` (rows: origin foreign, `null`, listed host with another scheme or port; query none, `?id=`, `?id`, `?other=1`) | `F1Server.Tests/WebApi/CrossOriginHubMiddlewareTests.cs` |
| AC1 | `WebHostingCorsWebSocketWithoutTokenFromUnlistedOriginIsForbidden` | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC2 | `WebHostingCorsWebSocketWithTokenFromUnlistedOriginConnects` (the origin `https://example.org` differs from the requested `127.0.0.1` host) | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC3 | `WebHostingCorsHubNegotiateFromUnlistedOriginGrantsNoAccess` | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC4 | `WebHostingCorsWebSocketWithoutTokenConnects` (rows: no origin, listed origin) | `F1Server.Tests/WebApi/WebHostingCorsTests.cs` |
| AC5 | `CrossOriginHubMiddlewareOtherEndpointIsNotRefused` (rows: negotiation, endpoint without `HubMetadata`, no endpoint; each with an unlisted origin and no token) | `F1Server.Tests/WebApi/CrossOriginHubMiddlewareTests.cs` |

Only the AC1 tests can fail first. AC2 to AC5 hold on the current code and are deferred to step 6. The middleware tests
use a `DefaultHttpContext` with an `Endpoint` carrying real metadata. The WebSocket tests use `ClientWebSocket` against
the Kestrel test host: `SetRequestHeader("Origin", …)`, `CollectHttpResponseDetails` for the status, `Proxy = null`
because the session sets proxy variables. AC2 takes `connectionToken` from a real `negotiate?negotiateVersion=1` answer.

## Approach

The connection token serves as proof that the browser let the page read the negotiation answer. The browser makes the
same-origin decision from the address the user opened, so no proxy matters.

- `CrossOriginHubMiddleware` answers `403` without calling the next delegate when all of these hold; otherwise it calls it:
  1. the matched endpoint has `HubMetadata`;
  2. it has no `NegotiateMetadata`;
  3. `StringValues.IsNullOrEmpty(request.Query["id"])`, the expression SignalR itself uses;
  4. the request has an unlisted origin.
- It must not test `IsWebSocketRequest` (fact 12: always false there) nor the path or method. Requests of other
  transports without a token failed with `400` before; from an unlisted origin they now get `403`.
- `CrossOriginRequest.HasUnlistedOrigin` holds the origin test `CrossOriginPostFilter` has today (`Origin` present and
  not allowed by the policy); the filter uses it too, behavior unchanged.
- `AddCrossOriginRules` also registers its `CorsPolicy` as singleton, which the middleware gets injected.
- `UseCrossOriginRules` calls `UseCors(CorsPolicyName)`, then `UseMiddleware<CrossOriginHubMiddleware>()`. In
  `StartWebHosting` it replaces the `UseCors` line one for one, after `UseRouting`, which sets the endpoint. The method
  does not grow.

Accepted forms, derived from SignalR's reading of the token:

| Request to the hub, unlisted origin | Result |
| ----------------------------------- | ------ |
| no `id`, `?id`, `?id=` | 403 |
| `ID=` in another case | same key for both, since both read `Request.Query` |
| repeated `id` | not empty for either; SignalR finds no such connection: 404 |
| unknown or expired token | 404 from SignalR, as today |
| other path case or trailing slash | same endpoint, same metadata: guarded |
| HTTP/2 `CONNECT` | guarded, the method is not read |

Early draft PR: no

## Options considered

Details in decision record 0031.

1. Require the connection token of unlisted origins: chosen.
2. Compare `Origin` with the host, nginx passing the port on (also option 4 of record 0030): breaks behind an outer
   proxy that replaces the host.
3. Listed origins only: breaks every default deployment.
4. `Sec-Fetch-Site`: missing on plain HTTP (fact 9).
5. Require the token without looking at `Origin`: breaks direct clients outside a browser.
6. A token of our own: duplicates the negotiation.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.WebApi` | `Core/CrossOriginHubMiddleware.cs` | new guard |
| `F1Server.WebApi` | `Core/CrossOriginRequest.cs` | new shared origin test |
| `F1Server.WebApi` | `Core/CrossOriginPostFilter.cs` | uses the shared origin test |
| `F1Server.WebApi` | `WebHosting.cs` | registers the policy, wires the middleware |

The web app and `default.conf` do not change.

## Signatures (for the Dev's skeleton)

- `internal sealed class CrossOriginHubMiddleware`
- `public CrossOriginHubMiddleware(RequestDelegate next, CorsPolicy policy)`
- `public Task InvokeAsync(HttpContext context)`
- `internal static class CrossOriginRequest`
- `internal static bool HasUnlistedOrigin(HttpRequest request, CorsPolicy policy)`
- `internal static void UseCrossOriginRules(IApplicationBuilder app)` in `WebHosting`

The skeleton holds for real: `HasUnlistedOrigin` with its use in `CrossOriginPostFilter`, the singleton registration,
`UseCrossOriginRules` and its call in `StartWebHosting`. Only `InvokeAsync` is a stub: it calls the next delegate.

## Test files

- `F1Server.Tests/WebApi/CrossOriginHubMiddlewareTests.cs` (new)
- `F1Server.Tests/WebApi/WebHostingCorsTests.cs` (extended). Its `CreateCorsWebApplication` calls `UseCors` directly;
  the Tester replaces that with `WebHosting.UseCrossOriginRules` in step 5.

No signature changes. All existing tests keep their assertions; `CrossOriginPostFilterTests` and
`WebHostingCorsHubNegotiateFromUnlistedOriginIsAnswered` pin the behavior that must stay.

No file needs a coverage exclusion. No test runs `StartWebHosting`, so its one changed line has no test; the Reviewer
checks that `UseCrossOriginRules` stands between `UseRouting` and `MapHub`.

## Areas

- `docs/areas/web-api.md` (+130 words): *Cross-origin access* gets the rule, *Limits and errors* its answer.
- `docs/areas/live-session.md` (+35 words): hub section and *Limits and errors* point to the rule.

## Documentation updates

All by the Dev, once the code is green.

- `docs/areas/web-api.md`, *Cross-origin access*: new bullet with the rule of AC1, AC2 and AC4, that a page of the web
  app's own origin gets its token from the negotiation behind any proxy, and that a page which skips the negotiation
  must be listed. "An allowed origin may call …" stays true.
- `docs/areas/web-api.md`, "What these rules do not stop": drop the `/live` clause; add that a proxy which removes
  `Origin` disables the origin rules.
- `docs/areas/web-api.md`, *Limits and errors*: `403` for the refused hub request, with the plain-text body the
  status code pages write; the problem-details sentence stays limited to the `POST`.
- `docs/areas/web-api.md`, *Related decisions*: link 0031.
- `docs/areas/live-session.md`: *The `/live` hub* gets one bullet linking the rule; in *Limits and errors* "accept every
  client without authentication" gets the exception.
- `docs/ARCHITECTURE.md`, *Web API & real-time updates*: the sentence on the allow-list and the `POST` guard also names
  the hub guard and links 0031.
- `README.md`, `F1SERVER_ALLOWED_ORIGINS` row: "may call the API cross-origin" also names `/live`.
- `AGENTS.md` and `.github/copilot-instructions.md`, *Web API and hosting*, same bullet in both: a hub request of an
  unlisted origin without a connection token is refused, so the web app never sets `skipNegotiation`.
- `.squad/project.md` (+6 words), *Security areas*: the `/live` entry names `CrossOriginHubMiddleware.cs`. The Dev reports
  the text, the orchestrator writes it.

Checked, no change: `docs/areas/deployment.md` (the proxy passes path, query and `Origin` as before),
`docs/areas/web-app.md`, `docs/UNIT_TESTS.md` (no new double). The pull request carries `breaking-change`: a browser
dashboard that skips the negotiation has to be listed.

## Architecture check

"Live updates are broadcast over the `/live` hub to every client" holds: every connected client still receives every
message, and the web app and clients outside a browser connect as before. "No authentication" stays; this is no access
control. Controllers, data access and observability are untouched.

## Security considerations

- [x] Byte or length limits: no limits.
- [x] Exceptions that reach a user: none.
- The guard relies on CORS withholding the token: AC3 pins it, and `AllowAnyOrigin` would undo it.
- It fails closed on `null` and malformed origins: anything not literally listed is unlisted.
- Remaining: DNS rebinding, a proxy that removes `Origin`, and any client outside a browser. A token fetched outside a
  browser needs access to the service, which already gives the data.
- A foreign page can still trigger negotiations it cannot read, as today; SignalR drops unused connections.

## Decision records

- `docs/decisions/0031-web-pages-need-a-connection-token-for-live.md` (Proposed)
- `docs/decisions/0030-cross-origin-access-is-an-allow-list.md`: unreleased (in no `v*` tag), its consequence on `/live`
  now points to 0031.

## Out of scope / follow-ups

- DNS rebinding: issue #824, open.
