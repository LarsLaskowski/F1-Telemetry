# Web API

## Scope

The rules every HTTP endpoint and the SignalR hub of the service share: when the HTTP API runs and where it listens,
routing, response formats, HTTP caching, cross-origin access, the missing authentication, the API description and the
health endpoints. The web app relies on it, and so does every other HTTP client of the service and the health checks of
both Docker images.

## Behavior

### When the HTTP API runs

- The service starts its HTTP API only when `F1SERVER_DB_HOST` and `F1SERVER_DB_NAME` are set and `F1SERVER_WEB` is
  `true` (case-insensitive). Any other value of `F1SERVER_WEB`, or no complete database configuration, leaves the
  service without HTTP API; it still receives telemetry. With `F1SERVER_WEB=true` and no database configuration it
  prints `No web interface: F1SERVER_WEB needs F1SERVER_DB_HOST and F1SERVER_DB_NAME`. The service Docker image sets `F1SERVER_WEB` to `true`.
- The HTTP API starts together with telemetry reception, after the telemetry ports are open. If the telemetry ports
  cannot be opened, the HTTP API does not start either.
- If the HTTP API itself fails to start (for example because its port is taken), the error is logged and the service
  keeps receiving telemetry without it.

### Listening address and environment

- In Development (`ASPNETCORE_ENVIRONMENT` set to `Development`) the HTTP API listens on port `4812` on all
  interfaces.
- Outside Development the standard ASP.NET Core settings decide the address (`ASPNETCORE_URLS`,
  `ASPNETCORE_HTTP_PORTS`); the service Docker image sets port `80` (see [Deployment](deployment.md)).
- Outside Development a request is redirected to HTTPS, and HSTS is sent, only when the service has an HTTPS endpoint.
  The Docker image configures none, so the service there answers plain HTTP.

### Routes and formats

- Every controller endpoint lives below `api/<controller>` (for example `api/sessions`, `api/health`). Route matching
  is case-insensitive, so `api/Sessions` and `api/sessions` are the same endpoint.
- The SignalR hub is reachable at `/live`; its methods and messages are described in [Live session](live-session.md).
- Request and response bodies are JSON with camel-case field names; enumerations are sent as numbers.
- An endpoint that reads data uses `GET`. An endpoint that changes data uses the matching verb (`POST`, `PUT` or
  `DELETE`), never `GET`, so that no link, image tag or other cross-site `GET` request can change data.
- The service does not serve the web app. It has no static files of its own; the web app is served by its own image
  (see [Deployment](deployment.md)).

### Caching

- The service sends no HTTP caching headers; clients and proxies do not cache API responses on the service's behalf.

### Cross-origin access

- A web page of another origin gets cross-origin access only when its origin is allowed. The allowed origins are the
  entries of `F1SERVER_ALLOWED_ORIGINS` and, in Development only, `http://localhost:4810`, `http://127.0.0.1:4810` and
  `http://localhost:4812`. Unset or blank, the variable allows no origin.
- The variable is a comma-separated list, read at start. Entries are trimmed and blank ones skipped. An entry is an
  absolute `http` or `https` URL without user info, query, fragment or a path other than `/`, for example
  `https://f1.example.org`. It is kept as a browser sends an origin: scheme and host in lower case, the port only when
  it is not the default one.
- Any other entry (`*`, `null`, a host without scheme, a wildcard host, …) is ignored, the others stay, and the service
  writes one line to the error output, without the value; `<n>` counts from 1, blank entries included:
  `Cross-origin access: entry <n> of F1SERVER_ALLOWED_ORIGINS is not an origin such as https://f1.example.org and is ignored`.
- An allowed origin may call every controller endpoint and the `/live` hub with any method and any request header,
  except deleting a track shape: that endpoint grants no cross-origin access to any origin. A preflight of any other
  origin is granted nothing. Credentials (cookies, HTTP authentication) are not allowed cross-origin.
- A `POST` to a controller endpoint is refused with `403`, before the action runs, when its `Origin` header is not an
  allowed origin and its content type is not JSON (`application/json` or a `+json` type); a browser can send such a
  request without a preflight. The service compares the header with the list only, so this also applies through the
  web app's proxy and to a page served from the service's own address. A request without `Origin` is not refused. The
  web app sends JSON with every `POST`.
- A request to the `/live` hub without a connection token (`id` in the query, missing or empty) is refused with `403`,
  and opens no connection, when its `Origin` header is not an allowed origin; the negotiation itself is not refused. A
  page of the web app's own origin reads the token from the negotiation behind any proxy, so a WebSocket with the token
  connects whatever its `Origin`. A page of an unlisted origin cannot read the token, so one that skips the
  negotiation has to be listed. A WebSocket without a token connects when it has no `Origin` or an allowed one.
- The web app's origin has to be allowed whenever the browser calls the service under another origin than the web
  app's, for example with `F1SERVER_URL` set; which address each build calls is described in
  [Web app](web-app.md#addresses-and-server-connection).
- What these rules do not stop: a page that reaches the service through DNS rebinding counts as same-origin; a client
  outside a browser is not restricted at all; behind a proxy that removes `Origin`, neither of the two refusals above
  applies.

### No authentication

- No endpoint and not the `/live` hub requires authentication or authorization: everyone who can reach the service
  can read all data and call every changing endpoint (create championships, delete sessions, delete track shapes, …).
- The service is meant for a private network. Exposing it beyond that exposes every changing endpoint as well; the
  verb rule above and [the cross-origin rules](#cross-origin-access) only limit what web pages of other origins can do
  through a browser.

### API description

- In Development the service serves an OpenAPI (Swagger) description at `/swagger/v1/swagger.json` and the Swagger UI
  at `/swagger`. Outside Development, including the Docker image, both answer `404`.

### Health endpoints

- `GET api/health` answers `200` with an empty body when the database was initialized at startup (connected and
  migrated, see [Storage](storage.md)), and `400` otherwise. It does not contact the database at request time. It is
  the health check of the web app image, which reaches it through its proxy.
- `GET api/serverhealth` is the health check of the service image. It answers `200` with an empty body only when the
  database was initialized at startup, the service is receiving telemetry (its telemetry ports are open) and the
  features configured for it (see [Observability](observability.md)) are ready, and `400` otherwise. The InfluxDB
  export counts as ready once InfluxDB answered the readiness check, which repeats every 10 seconds until then; a feature that is not configured is
  not checked.
- Neither health endpoint says in its response which check failed; the failing check is logged by the service.

## Limits and errors

- An unknown path answers `404` with a plain-text body (`Status Code: 404; Not Found`).
- An endpoint that rejects a request without a body of its own (for example the `400` of a health check, or a request
  whose parameters cannot be bound) answers with a problem-details body (`application/problem+json`: `type`, `title`,
  `status`, `traceId`).
- A `POST` refused by the [cross-origin rules](#cross-origin-access) answers `403` with a problem-details body.
- A hub request refused by those rules answers `403` with a plain-text body (`Status Code: 403; Forbidden`).
- An unexpected error answers `500` without error details outside Development; in Development a developer error page
  is shown.
- How individual endpoints report "not found" or invalid input is described in their domain area.

## Related decisions

- [0030: Cross-origin access is an allow-list that is empty by default](../decisions/0030-cross-origin-access-is-an-allow-list.md)
- [0031: A web page needs a connection token to open the live hub](../decisions/0031-web-pages-need-a-connection-token-for-live.md)

## Not here

- The individual endpoints and their data: [Sessions](sessions.md),
  [Championships and statistics](championships-statistics.md), [Track shapes](track-shapes.md) and
  [Live session](live-session.md).
- The `/live` hub's methods, messages and groups: [Live session](live-session.md).
- How the web app image proxies `/api` and `/live` to the service, and the Docker `HEALTHCHECK` settings:
  [Deployment](deployment.md).
- The database variables (`F1SERVER_DB_*`) and how the database is initialized: [Storage](storage.md).
- Traces, metrics and logs of HTTP requests: [Observability](observability.md).
