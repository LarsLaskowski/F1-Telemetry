# Deployment

## Scope

How F1-Telemetry runs as Docker containers: the service image and the web app image, the ports they expose, how the web
app image is configured to reach the service, how it forwards `/api` and `/live` to it, and the Docker health checks of
both. Operators who run the images (with Docker Compose, `docker run` or behind a reverse proxy) rely on it.

## Behavior

### The two images

| Image | Contents | Exposed ports |
| ----- | -------- | ------------- |
| `networlddev/f1-telemetry` (service) | the .NET service: telemetry reception, processing, storage, HTTP API and `/live` hub | `20777/udp`, `20778/tcp`, `80/tcp` |
| `networlddev/f1-telemetry-app` (web app) | the compiled web app, served by nginx, plus the proxy to the service | `80/tcp` |

- Both images are based on Alpine Linux.
- The web app image contains no .NET runtime and the service image no web app files; each image can be started,
  stopped and updated on its own.

### Service image

- `20777/udp` is the telemetry port the game sends to and `20778/tcp` the replay port; what the service accepts on them
  is described in [Telemetry ingestion](telemetry-ingestion.md). Both have to be published for the game and the replay
  client to reach the service.
- The HTTP API and the `/live` hub listen on port `80` inside the container (`ASPNETCORE_HTTP_PORTS=80`); it is
  plain HTTP. Publishing it is only needed when something other than the web app container calls the service, or
  when the web app container reaches the service through the Docker host.
- The image runs the service in container mode: it keeps running without a terminal and does not wait for a key press.
  If the telemetry ports cannot be opened at startup, the service process ends and the container stops. An
  incomplete database configuration or a failed database start-up ends the process with exit code 1 and stops the
  container; a restart policy starts it again.
- The image declares one volume, `/var/f1-telemetry`, where the raw packet log is written (see
  [Telemetry ingestion](telemetry-ingestion.md)).
- The image sets defaults for variables owned by other areas: the HTTP API switch `F1SERVER_WEB`
  ([Web API](web-api.md)), the OTLP target `F1SERVER_OTLP_TARGET` ([Observability](observability.md)), the database
  type ([Storage](storage.md)) and raw packet logging ([Telemetry ingestion](telemetry-ingestion.md)).

### Web app image configuration

The web app image is configured with three environment variables, applied every time the container starts:

| Variable | Meaning |
| -------- | ------- |
| `F1SERVER_HOST` | Required. Host name or address of the service as seen from the web app container. |
| `F1SERVER_PORT` | Port of the service's HTTP API as seen from the web app container: `80` when both containers share a Docker network, the published port when the service is reached through the Docker host. Default `80`. |
| `F1SERVER_URL` | Optional, empty by default. Base URL under which the **browser** calls the service, without a trailing slash. |

- With `F1SERVER_URL` empty (recommended), the browser calls `/api/...` and `/live` on the web app's own origin and
  the web app container forwards them to the service. Only the web app container then has to be reachable by
  browsers, for example through a reverse proxy or a tunnel.
- With `F1SERVER_URL` set, the browser calls `<F1SERVER_URL>/api/...` and `<F1SERVER_URL>/live` directly, so that URL
  has to be reachable from the browser. When it has another origin than the web app, the service allows these calls only
  if the web app's origin is listed in `F1SERVER_ALLOWED_ORIGINS` of the service (see
  [Web API](web-api.md#cross-origin-access)).
- To address the service by its container or service name, both containers have to be attached to the same
  user-defined Docker network (Docker Compose creates one). The default `bridge` network does not resolve container
  names, and a network attached with `docker network connect` is lost when the container is recreated.

### Proxying `/api` and `/live`

- The web app container listens on port `80` and forwards the paths `/api` and `/live` and every path below them
  (`/api/...`, `/live/...`) to `http://F1SERVER_HOST:F1SERVER_PORT`, with the original path, over HTTP/1.1. It passes
  the headers `Host`, `X-Real-IP`, `X-Forwarded-For` and `X-Forwarded-Host` on.
- The requested host name reaches the service this way, so the service's
  [host check](web-api.md#accepted-host-names) covers the web app's `/api` and `/live`. The web app's own files are
  served for any host.
- For `/live` it also forwards WebSocket upgrades (`Upgrade` and `Connection` headers), does not buffer responses and
  keeps a connection open for up to 1 hour without data from the service.
- A service that refuses the connection is answered with `502`, one that does not answer in time with `504`, each with
  nginx's built-in error page; the service's own error responses pass through unchanged.
- Every other path, also one that only begins with `/api` or `/live` (the web app's page `/livesession`), is answered
  from the web app's files; a path that is not a file answers with the web app's
  `index.html`. `index.html`, also where it answers another path, and `/assets/env.js` are sent with
  `Cache-Control: no-cache`, so a browser picks up a new version or a changed `F1SERVER_URL` on its next load; the
  other files are sent without it.

### Name resolution at startup

- The web app container resolves `F1SERVER_HOST` once, when it starts. If the name cannot be resolved, or
  `F1SERVER_HOST` is empty, the web server does not start and the container exits.
- A service that later gets another address is not followed; the web app container has to be restarted.

### Health checks

| Image | Check | Healthy when |
| ----- | ----- | ------------ |
| service | `GET http://localhost/api/serverhealth` inside the container | the endpoint answers `200` |
| web app | `GET http://localhost/api/health` inside the container, i.e. through the proxy | the service answers `200` |

- Both checks run every 5 minutes with a timeout of 3 seconds; a container counts as unhealthy after 5 failed checks
  in a row. What the endpoints check is described in [Web API](web-api.md).
- The web app's health therefore also reports whether the service is reachable and its database initialized.

### Time zone

- All timestamps of the service — stored, returned by the API, written to logs and files — are UTC. `TZ` does not
  change them; the service image sets it empty.

## Limits and errors

- A missing or unresolvable `F1SERVER_HOST` stops the web app container at startup (see above).
- While the service is not reachable, the web app container stays up and serves the web app, but every `/api` and
  `/live` request fails with `502` or `504`.
- A service started without `F1SERVER_WEB=true` or without a complete database configuration answers no HTTP at all (see
  [Web API](web-api.md)); the web app's proxied calls and both health checks then fail.

## Related decisions

None recorded yet.

## Not here

- Database variables (`F1SERVER_DATABASE_TYPE`, `F1SERVER_DB_*`): [Storage](storage.md).
- OTLP variables (`F1SERVER_OTLP_*`): [Observability](observability.md).
- The meaning of the telemetry and replay ports and raw packet logging: [Telemetry ingestion](telemetry-ingestion.md).
- HTTP API rules and the health endpoints' checks: [Web API](web-api.md).
- A complete Docker Compose example and the setup steps: [`README.md`](../../README.md).
- How images are built and released: [`ARCHITECTURE.md`](../ARCHITECTURE.md) (*CI/CD & releases*).
