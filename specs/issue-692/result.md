**Issue #692: Lead result (mode plan)**

**Tier: `patch/security`.** The fix is two exact edits to the nginx config `F1ServerApp/conf/default.conf`, each changing only a `location` match (a configuration value), plus one area-document wording edit. The diff is about 10 changed lines, under `PATCH_MAX_LINES` 30. It adds no dependency, permission or schema change. It is `/security` because the config file is in a security area (below) and is Docker configuration. It is not tier `security`: it creates, changes or removes no security control. The paths it stops proxying (`/livesession`, `/apixyz`, `/livexyz`) have no route on the service (`MapHub<LiveSessionHub>("/live")` in `F1Server.WebApi/WebHosting.cs:347`, all controllers under `api/[controller]`). So what the service exposes through the proxy stays the same in practice.

**Security areas touched:** Web app container (`.squad/project.md`): the nginx proxy config that `F1ServerApp/docker_entrypoint.sh` renders. Also Docker configuration (the config is copied into the image by `F1ServerApp/Dockerfile:32`).

No `plan.md`, no decision record (choosing the regex form over the duplicated block is routine and has no lasting weight), no `docs/ARCHITECTURE.md` change.

**Verified facts (checked by reading)**
1. `location /live` and `location /api` are prefix locations in `F1ServerApp/conf/default.conf`. Under nginx's location rules a prefix location matches any normalized URI that begins with that string, so `/livesession` and `/apixyz` match. Status: confirmed by reading. Probe P1 and P6 on the unfixed head show it on a real nginx.
2. `livesession` is an Angular route (`F1ServerApp/src/app/app.module.ts:8`). No route starts with `api`, so `/api` is hardening only. `**` redirects to `''`. Confirmed.
3. SignalR uses only `/live` and the paths below it. The hub is mapped at `"/live"`. The client calls `withUrl(baseUrl + 'live')` (`signalr.service.ts:136`) and adds `/live/negotiate` and `/live?id=…` itself. Confirmed.
4. The web app calls only `api/...` paths (`home.component.ts`, `tracks.component.ts`). Demo data lives under `/demo-data/api/`, which never starts with `/api`. Confirmed.
5. Same-origin (`F1SERVER_URL` empty) is the recommended default (`README.md:119`, `docs/areas/deployment.md:50`). Confirmed.
6. The "related caching issue" is already fixed on `main` (#773, `4ae1c78`). `try_files $uri $uri/ /index.html` redirects internally to `/index.html`, where `location = /index.html` adds `Cache-Control: no-cache`. Once `/livesession` falls to `location /`, it gets that header. Confirmed by reading; probe P1 checks it.
7. Location precedence after the edit: exact matches (`= /index.html`, `= /assets/env.js`) are checked first, then the longest prefix (`/`) is remembered, then regex locations in file order. There are no other regex locations, so `^/live(/|$)` and `^/api(/|$)` win over `/` and lose to nothing. Matching runs on the decoded, normalized URI, as the prefix match does today. Confirmed by reading.
8. `proxy_pass http://f1-docker-server;` has no URI part, so it is allowed in a regex location and passes the original request URI unchanged, as today. Confirmed by reading.
9. `docs/areas/deployment.md:61` says the container forwards "every request whose path starts with `/api` or `/live`". That describes the bug and must change. This is the related documentation defect. Confirmed.

**Exact edits (applied by the orchestrator)**

E1, `F1ServerApp/conf/default.conf`:
- `  location /api {` becomes `  location ~ ^/api(/|$) {`

E2, `F1ServerApp/conf/default.conf`:
- `  location /live {` becomes `  location ~ ^/live(/|$) {`
- All nine directives inside the block stay byte-identical (`proxy_pass`, four `proxy_set_header`, `Upgrade`, `Connection`, `proxy_buffering off`, `proxy_read_timeout 1h`).

E3, `docs/areas/deployment.md` (area document, about +20 words, far below `AREA_MAX_WORDS`).

Lines 61–63 now read:
```
- The web app container listens on port `80` and forwards every request whose path starts with `/api` or `/live` to
  `http://F1SERVER_HOST:F1SERVER_PORT`, with the original path, over HTTP/1.1. It passes the headers `Host`,
  `X-Real-IP`, `X-Forwarded-For` and `X-Forwarded-Host` on.
```
They become:
```
- The web app container listens on port `80` and forwards the paths `/api` and `/live` and every path below them
  (`/api/...`, `/live/...`) to `http://F1SERVER_HOST:F1SERVER_PORT`, with the original path, over HTTP/1.1. It passes
  the headers `Host`, `X-Real-IP`, `X-Forwarded-For` and `X-Forwarded-Host` on.
```
Line 68 now reads:
```
- Every other path is answered from the web app's files; a path that is not a file answers with the web app's
```
It becomes these two lines; lines 69–71 stay as they are:
```
- Every other path, also one that only begins with `/api` or `/live` (the web app's page `/livesession`), is answered
  from the web app's files; a path that is not a file answers with the web app's
```

No other document changes. I swept README, ARCHITECTURE and the areas for statements about which paths are proxied:
- `README.md:119/121` ("proxies `/api` and `/live`") stays true, as the issue's last criterion expects.
- `docs/areas/README.md:40` ("nginx proxy for `/api` and `/live`") stays true.
- `docs/areas/deployment.md:6` and `:98–99` stay true.
- `docs/ARCHITECTURE.md:350` only points to the area document.
- There is no changelog file. The PR takes the bug-fix release-notes label (CONTRIBUTING).

**Acceptance criteria**
- AC1: `GET /livesession` (and `/livesession?x=1`) is answered by nginx with `200`, the web app's `index.html` and `Cache-Control: no-cache`. It is not sent to the service.
- AC2: `/live`, `/live/negotiate` and `/live?id=…` with a WebSocket upgrade are still proxied. `Upgrade` and `Connection: upgrade` and the `Host`/`X-Real-IP`/`X-Forwarded-*` headers are forwarded, and buffering stays off with the 1 h read timeout.
- AC3: `/api` and `/api/...` are still proxied. Paths that only begin with the letters (`/apixyz`, `/livexyz`) are answered from the web app's files.
- AC4: the exact locations `/index.html` and `/assets/env.js`, and other deep links (`/sessionsview`), behave as before.
- AC5: `docs/areas/deployment.md` states the new matching rule (E3). README is unchanged.

**Check per edit.** This is the gate for a configuration file under *Gates of a patch*. No unit test can cover an nginx config. Owner: the orchestrator. It is run once on the unfixed head and once after E1–E2.
- Where: Docker with `nginx:1-alpine`, the image's own base. If the daemon is not running, start it as root (*Criteria verified only in CI*). Fallback: an nginx ≥ 1.18 installed in the sandbox, with the same files under a scratch prefix.
- Setup in the scratchpad:
  - Render the config exactly as the entrypoint does: `F1SERVER_HOST=127.0.0.1 F1SERVER_PORT=8081 envsubst '${F1SERVER_HOST} ${F1SERVER_PORT}' < F1ServerApp/conf/default.conf > <scratch>/conf.d/default.conf`.
  - Add a stub upstream `<scratch>/conf.d/stub.conf`: `server { listen 8081; location / { return 200 "UPSTREAM $request_method $request_uri upgrade=$http_upgrade connection=$http_connection\n"; } }`.
  - Add `<scratch>/html/index.html` containing `INDEX-MARKER` and `<scratch>/html/assets/env.js`.
  - Mount both read-only on `/etc/nginx/conf.d` and `/usr/share/nginx/html`.
  - Run `nginx -t`, which must pass.
- Probes with `curl -si http://localhost:<port>…`:

| Probe | Request | Unfixed head | After the fix |
|---|---|---|---|
| P1 | `GET /livesession` | `UPSTREAM` (reproduces the bug) | `200`, `INDEX-MARKER`, `Cache-Control: no-cache` |
| P2 | `GET /livesession?x=1` | – | as P1 |
| P3 | `GET /live?id=a` with `-H 'Upgrade: websocket' -H 'Connection: Upgrade'` | – | `UPSTREAM GET /live?id=a upgrade=websocket connection=upgrade` |
| P4 | `POST /live/negotiate?negotiateVersion=1` | – | `UPSTREAM POST /live/negotiate?negotiateVersion=1` |
| P5 | `GET /live`, `GET /api`, `GET /api/health` | – | each `UPSTREAM` with its path |
| P6 | `GET /apixyz`, `GET /livexyz` | `UPSTREAM` | `INDEX-MARKER` |
| P7 | `GET /index.html`, `GET /assets/env.js`, `GET /sessionsview` | – | from files, each with `Cache-Control: no-cache` |

- Coverage of the criteria: AC1 by P1/P2; AC2 by P3/P4 plus the diff showing the block's nine directives unchanged (Reviewer/Security); AC3 by P5/P6; AC4 by P7; AC5 by the diff.
- The orchestrator logs each probe's result.
- The issue's browser F5 check is not required: P1 and P3/P4 cover the server side. It is optional for the Product Manager.

**Options considered**
- **Regex locations `~ ^/live(/|$)` and `~ ^/api(/|$)` (chosen):** two changed lines, and the directives stay in one place.
- **`location = /live` plus `location /live/` with the nine proxy lines duplicated (rejected):** about 12 more lines and two copies of the same block to keep in sync.
- **Exact and prefix locations sharing a new include file (rejected):** needs a new file and a Dockerfile `COPY` for a two-line fix.
- **Fixing only `/live` and leaving `/api` (rejected):** the issue asks for the `/api` hardening and it costs one line.

**Noted, no action:** `X-Forwarded-Host $server_name` sends an empty value because the server has no `server_name`. The service reads no forwarded headers (no `ForwardedHeaders` anywhere in the code), so nothing breaks today.

Grouping: single issue, no Triage groups.

Files: `/home/user/F1-Telemetry/F1ServerApp/conf/default.conf`, `/home/user/F1-Telemetry/docs/areas/deployment.md`, work folder `/home/user/F1-Telemetry/specs/issue-692/` (`result.md` is written by the orchestrator from this result).

RESULT: DONE
