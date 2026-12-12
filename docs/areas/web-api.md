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

- Every origin may call every endpoint and the `/live` hub cross-origin, with any method and any request header,
  except deleting a track shape: that endpoint grants no cross-origin access, so a web page of another origin cannot
  send the `DELETE`. Same-origin calls through the web app's proxy and clients outside a browser can call it.
  Credentials (cookies, HTTP authentication) are not allowed cross-origin; the web app sends none.
- The policy only matters when the browser calls the service directly (`F1SERVER_URL` set, see
  [Deployment](deployment.md)); through the web app's proxy the calls are same-origin.

### No authentication

- No endpoint and not the `/live` hub requires authentication or authorization: everyone who can reach the service
  can read all data and call every changing endpoint (create championships, delete sessions, delete track shapes, …).
- The service is meant for a private network. Exposing it beyond that exposes every changing endpoint as well;
  the verb rule above stops only changes triggered by a plain link or a cross-site `GET`: under the any-origin policy
  a preflighted `POST` or `DELETE` from another site passes, except deleting a track shape, which grants no
  cross-origin access.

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
- An unexpected error answers `500` without error details outside Development; in Development a developer error page
  is shown.
- How individual endpoints report "not found" or invalid input is described in their domain area.

## Related decisions

None recorded yet.

## Not here

- The individual endpoints and their data: [Sessions](sessions.md),
  [Championships and statistics](championships-statistics.md), [Track shapes](track-shapes.md) and
  [Live session](live-session.md).
- The `/live` hub's methods, messages and groups: [Live session](live-session.md).
- How the web app image proxies `/api` and `/live` to the service, and the Docker `HEALTHCHECK` settings:
  [Deployment](deployment.md).
- The database variables (`F1SERVER_DB_*`) and how the database is initialized: [Storage](storage.md).
- Traces, metrics and logs of HTTP requests: [Observability](observability.md).
