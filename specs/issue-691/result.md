## Lead result: Issue #691 (mode plan)

**Tier: `patch/security`.** The fix is one configuration value in `F1ServerApp/conf/default.conf`: the `try_files` line of `location /`. Together with an optional one-sentence edit to the area document, the diff stays far below `PATCH_MAX_LINES` (30). It adds no logic or control flow, no dependency, no permission and no schema change. The file is the nginx proxy config that `F1ServerApp/docker_entrypoint.sh` renders. That puts it in the security area "Web app container" in `.squad/project.md`, and it is Docker configuration, so the tier is `patch/security`. `Cache-Control: no-cache` decides freshness only. It creates, changes or removes no security control, so this is not tier `security`.

**Security areas touched:** Web app container (`F1ServerApp/conf/default.conf`, the nginx proxy config that `docker_entrypoint.sh` renders), and Docker configuration.

**Grouping.** The request names one issue, #691. **#692** ("nginx: reloading the /livesession page is proxied to the backend") is open and touches the same file, but it stays a **separate run**, even though the issue says both may share a PR. #692 changes which paths reach the backend (`location /live` becomes `= /live` plus `/live/`). That is a routing change with a design choice about duplicating the block or adding an include file. It belongs at least in tier `standard`, maybe `security`, with a plan of its own, and putting it here would leave the `patch` tier. One consequence for this run: `/livesession` still does not fall back to `index.html` after this fix, because it is proxied. The first criterion's "every route that falls back" therefore excludes it until #692 is fixed.

### Root cause
`F1ServerApp/conf/default.conf`, `location /`: `try_files $uri $uri/ /index.html =404;`. nginx makes an internal redirect only to the **last** parameter. Because that is `=404`, `/index.html` is served as a file inside `location /`, and `location = /index.html`, which holds `add_header Cache-Control "no-cache"`, is never used for deep links. `GET /` gets the header today only because `$uri/` plus the `index` directive cause an internal redirect to `/index.html`.

### Verified facts
| # | Claim | Evidence | Status |
|---|---|---|---|
| 1 | `location /` holds `try_files $uri $uri/ /index.html =404;` and `location = /index.html` adds `Cache-Control "no-cache"` | `F1ServerApp/conf/default.conf` lines 19–28 on e1e90b0 | confirmed |
| 2 | `try_files` redirects internally only to its last parameter; the earlier ones are checked as files and served in the current location | nginx `ngx_http_core_module` documentation for `try_files` | confirmed (docs) |
| 3 | With `/index.html` last, a missing path is redirected internally to `/index.html` and matches `location = /index.html`, which sends the header | follows from 2 plus exact-match location priority; the check below measures it | unverified until the check runs |
| 4 | Dropping `=404` changes no status: `/index.html` always exists in the image, so `=404` was never reached. Without the file, the redirected request also answers 404 | Dockerfile copies `dist/f1-server-app/browser` into the web root | confirmed |
| 5 | The template stays valid for `envsubst`: the entrypoint replaces only `${F1SERVER_HOST}` and `${F1SERVER_PORT}`, and the edited line has no `$` variable apart from nginx's own `$uri` | `F1ServerApp/docker_entrypoint.sh` line 4 | confirmed |
| 6 | No test, script or workflow reads `default.conf` | grep over `*.cs`, `*.ts`, `*.json`, `*.py`, `*.yml`, `*.sh`: only the Dockerfile `COPY` and the entrypoint | confirmed |
| 7 | `docs/areas/deployment.md` (*Proxying `/api` and `/live`*) already says that `index.html` is sent with `no-cache`; that is untrue today for deep links | `docs/areas/deployment.md` lines 68–70 | confirmed |
| 8 | Issue table: `/tracks` and `/sessions/5` lack the header, while `/`, `/index.html` and `/assets/env.js` have it | consistent with facts 1–2 by reading; the check below measures it on the unfixed head | unverified until the check runs |

### Exact edits
1. `F1ServerApp/conf/default.conf`, in `location /`:
   - before: `      try_files $uri $uri/ /index.html =404;`
   - after: `      try_files $uri $uri/ /index.html;`
   No other line changes. No `add_header` goes into `location /`, and `/api` and `/live` stay as they are.
2. `docs/areas/deployment.md`, section *Proxying `/api` and `/live`*. Replace the bullet
   ```
   - Every other path is answered from the web app's files; a path that is not a file answers with the web app's
     `index.html`. `index.html` and `/assets/env.js` are sent with `Cache-Control: no-cache`, so a browser picks up a new
     version or a changed `F1SERVER_URL` on its next load.
   ```
   with
   ```
   - Every other path is answered from the web app's files; a path that is not a file answers with the web app's
     `index.html`. `index.html`, also where it answers another path, and `/assets/env.js` are sent with
     `Cache-Control: no-cache`, so a browser picks up a new version or a changed `F1SERVER_URL` on its next load; the
     other files are sent without it.
   ```
   This is about 8 words more, and the document stays far below `AREA_MAX_WORDS`. Because the change touches `docs/areas/`, the stamp runs `decision-check.py`.

Nothing else needs updating. `README.md`, `docs/ARCHITECTURE.md` (it only points to the deployment area document) and the PR template checklist have nothing to change, and there is no changelog. **Decision records: none**; this is the obvious fix and no record covers nginx caching.

### Acceptance criteria
- **AC1:** Every path that falls back to `index.html` (`/tracks`, `/sessions/5`, `/assets/missing.png`) answers `200` with `Cache-Control: no-cache`, as do `/`, `/index.html` and `/assets/env.js`. `/livesession` is excluded until #692.
- **AC2:** An existing static file (a bundle such as `/main-abc.js`) answers `200` without a `Cache-Control` header.
- **AC3:** `/api/...` and `/live/...` are still proxied to the upstream (with no service listening, nginx answers `502` instead of `index.html`). Their location blocks are unchanged in the diff.
- **AC4:** The template still renders with the image's `docker_entrypoint.sh` and nginx starts with the result.

### Test or check per edit
No production or test code changes, so no unit test and no Tester launch. For the *Gates of a patch*:
- **Edit 1** (configuration file row): the check below, run through `gate-stamp.py --check "bash <path of the saved script>"`. It covers AC1–AC4. It runs the downloaded `nginx:1-alpine` image, so **the orchestrator owns it**. Start `dockerd` as root first if no daemon is running (*Criteria verified only in CI*). I recommend running it once on the unfixed head before the edit and logging that it fails on `/tracks`, `/sessions/5` and `/assets/missing.png`. That shows the check detects the defect and settles facts 3 and 8.
- **Edit 2** (documentation row): *Format check*, plus `decision-check.py` through the stamp. The Reviewer confirms the sentence matches what the check measured.
- The *Image build check* does not apply: `default.conf` is copied at runtime and is not a restore-sensitive input.
- Review round: `squad-security` in mode `diff` (`patch/security`). It confirms the diff changes only the `try_files` line plus the area-document sentence, and that `/api` and `/live` are untouched (AC3).

Check script. The orchestrator saves it outside the repository, for example in its scratchpad:
```bash
#!/usr/bin/env bash
# Issue #691: run the repository's nginx template in nginx:1-alpine and compare status and Cache-Control.
set -euo pipefail
repo="$(git rev-parse --show-toplevel)"
web="$(mktemp -d)"
mkdir -p "$web/assets"
printf 'app\n' > "$web/index.html"
printf 'bundle\n' > "$web/main-abc.js"
printf 'window.env = { url: "${F1SERVER_URL}" };\n' > "$web/assets/env.template.js"
chmod -R a+rX "$web"
cid="$(docker run -d -e F1SERVER_HOST=localhost -e F1SERVER_PORT=8080 \
  -v "$repo/F1ServerApp/conf/default.conf:/etc/nginx/conf.d/default.conf.template:ro" \
  -v "$repo/F1ServerApp/docker_entrypoint.sh:/docker_entrypoint.sh:ro" \
  -v "$web:/usr/share/nginx/html" \
  --entrypoint /bin/sh nginx:1-alpine /docker_entrypoint.sh nginx -g 'daemon off;')"
trap 'docker rm -f "$cid" >/dev/null; rm -rf "$web"' EXIT
for _ in $(seq 50); do docker exec "$cid" wget -q -O /dev/null http://localhost/index.html && break; sleep 0.2; done
docker exec "$cid" nginx -t
hdr() { docker exec "$cid" wget -S -O /dev/null "http://localhost$1" 2>&1 | tr -d '\r' \
  | grep -E '^ +HTTP/|^ +Cache-Control:' | sed 's/^ *//' | paste -sd' ' - || true; }
fail=0
expect() { got="$(hdr "$1")"; if [ "$got" = "$2" ]; then echo "ok   $1: $got"; else echo "FAIL $1: '$got' (expected '$2')"; fail=1; fi; }
for p in / /index.html /tracks /sessions/5 /assets/env.js /assets/missing.png; do
  expect "$p" 'HTTP/1.1 200 OK Cache-Control: no-cache'
done
expect /main-abc.js 'HTTP/1.1 200 OK'
expect /api/health 'HTTP/1.1 502 Bad Gateway'
expect /live/negotiate 'HTTP/1.1 502 Bad Gateway'
exit "$fail"
```
Runtime details I could not check beforehand: whether the session can pull `nginx:1-alpine` through the proxy, and that busybox `wget -S` in that image prints headers in this format. The check fails closed: a missing image, a failed start or an unexpected header format all produce `FAIL` or a non-zero exit, never a pass. If the image cannot be pulled, that is a blocker for the orchestrator to report and not a reason to skip the check.

### Out of scope / follow-ups
- #692 (`/livesession` proxied): already filed, separate run.

RESULT: DONE
