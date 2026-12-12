# Plan: Build the demo configuration in CI and make the demo data script fail closed

Source: Issue #698
Tier: standard — the demo data script changes behavior (new failures, a new flag, a staged export) and CI gains a build step; no security control is created, changed or removed.
Security areas touched: CI workflow `.github/workflows/ci.yml` (job `build-frontend`: one `run` step added; permissions, secrets, triggers and actions unchanged)

## Problem / root cause

Three gaps in the tooling of the GitHub Pages demo (#685):

1. `F1ServerApp/src/app/demo/demo-signalr.service.ts` and `demo-providers.demo.ts` are compiled only by the `demo`
   configuration (`F1ServerApp/angular.json`, `fileReplacements`); `build-frontend` in `.github/workflows/ci.yml`
   (lines 228–233) runs `npm run build` and `npm test`, and no spec imports either file. `npm run build:demo` runs only
   in `.github/workflows/demo.yml` on a release tag.
2. `F1ServerApp/demo/export-demo-data.mjs`: `record` (line 175) and `exportApi` (line 378) only warn without `--name`;
   `verify` (lines 510–533) loops over zero names and prints `… files checked, none of the 0 names found.`, exit 0.
3. `exportApi` deletes `api` (line 383) before the first request, and `fetchApi` (lines 151–154) returns "not found"
   for every `404`, so an unreachable server empties the folder and a renamed route is skipped silently.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The two demo files are compiled by no CI step | `tsconfig.app.json` `files: src/main.ts`; `tsconfig.spec.json` includes `src/**/*.spec.ts` only; no spec imports `demo-signalr.service` or `demo-providers.demo` (grep); `ci.yml` 228–233 | confirmed |
| 2 | `verify` without `--name` exits 0 | `export-demo-data.mjs` 510–533: name loop over `[]`, no other check than `verifyRecordingTime` | confirmed |
| 3 | `export` deletes `api` before the first request | line 383 before `save('games')` at 413 | confirmed |
| 4 | Among the exported routes only the shape endpoints answer `404` for an expected reason | `NotFound()` in GET actions: `SessionsController.GetSession` (183, missing session), `TracksController.GetTrack` (84, missing track), `GetLatestTrackShape` (110) and `GetTrackShape` (135, no learned outline); the export requests sessions and tracks only from the server's own lists | confirmed |
| 5 | `retime` and `record` call `verify()` at their end; `retime` takes no `--name` (usage text line 61) | lines 305, 367, 61 | confirmed |
| 6 | Node's `parseArgs` accepts a boolean option named `no-anonymize` without `allowNegative` (`--no-anonymize` → `true`, absent → `false`, `--no-anonymize=true` → error) | probe with Node 22.23.5 in the scratchpad | confirmed |
| 7 | The committed demo data (129 files) holds no match of the e-mail pattern nor of the IPv4 pattern of *Approach* | scan of `F1ServerApp/src/demo-data` with both patterns: 0 matches | confirmed |
| 8 | The sandbox's Node 22.23.5 meets Angular 22.3's engine range (`^22.22.3 \|\| ^24.15.0 \|\| >=26.0.0`), so the demo build runs locally | `package-lock.json` engines of `@angular/build`, `@angular/core` | confirmed |
| 9 | The script is in no Docker build context (`F1ServerApp/.dockerignore` lists `demo/` and `src/demo-data/`) | `.dockerignore` | confirmed |
| 10 | `npm run build:demo` passes on the current head, so the new CI step starts green | to verify: the Dev runs *Frontend restore* and `npm run build:demo` in step 6 and quotes the result | unverified |

## Acceptance criteria

- AC1: `build-frontend` in `.github/workflows/ci.yml` runs a step `Build demo` (`npm run build:demo`) right after
  `Build`, on both Node versions of the matrix, with the install step unchanged; a defect that only the `demo`
  configuration compiles fails that step while `npm run build` passes.
- AC2: `verify` without `--name` exits non-zero with `At least one --name is required to verify the demo data.`,
  also when `--no-anonymize` is given.
- AC3: `record` and `export` without `--name` exit non-zero with
  `At least one --name is required; pass --no-anonymize to write the data without anonymization.` before any request
  to the server; with `--no-anonymize` they print today's warning `Warning: no --name given, the names are not
  anonymized.` and continue. `retime` still runs without `--name`.
- AC4: `export` writes into `api.tmp` next to `api` and replaces `api` only after every request succeeded; on any
  failure (unreachable server, an error status) `api` is untouched and `api.tmp` is removed; a leftover `api.tmp` from
  an earlier run never ends up in the result.
- AC5: a `404` stops `export` with `GET api/<path> failed: 404 Not Found` (the existing error text), except on
  `tracks/track/<id>/shape` and `tracks/track/<id>/shape/<gameId>`, which are marked optional and skipped as today.
- AC6: `verify` (and so `record`, `export`, `retime`) fails with `The demo data is not anonymized.` when a file below
  the output folder contains an e-mail address or an IPv4 address other than `127.0.0.1` and `0.0.0.0`, each finding
  printed on its own line; it needs no name.
- AC7: `npm run demo:verify -- --name <name>` still succeeds on the committed demo data.
- AC8: `F1ServerApp/README.md`, the usage text, `docs/areas/web-app.md` and the demo paragraphs of
  `docs/ARCHITECTURE.md` describe the changed behavior.

## Tests per criterion

The script has no test runner and no unit test ([0020](../../docs/decisions/0020-the-demo-data-script-is-checked-by-running-it.md)):
its criteria are checked by running it. The Tester runs them in step 6 (mode `coverage`) in a scratch worktree of the
branch head after *Frontend restore*, never on the repository's working tree, and reports each command with its exit
code and the lines that decide it. Step 4 has no skeleton (no API) and step 5 writes no test.

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | check: the Tester, in the scratch worktree, applies a planted defect (a call of a member that does not exist, `this.http.gett`, in `demo-signalr.service.ts`): `npm run build` exits 0, `npm run build:demo` exits non-zero; reverted, `npm run build:demo` exits 0; the PR's CI shows `Build demo` green on Node 24 and 26 | — |
| AC2 | check: the Tester runs `node demo/export-demo-data.mjs verify` and `verify --no-anonymize`: exit 1 and the exact text, each | — |
| AC3 | check: the Tester runs `record` and `export` without `--name` against `--server http://127.0.0.1:9/` (exit 1, the exact text, no `fetch failed`); `export --no-anonymize` against the same server (the warning, then exit 1); `retime` without `--name` on the committed data (exit 0) | — |
| AC4 | check: the Tester runs `export --name X --server http://127.0.0.1:9/` on the default output folder (`git status --porcelain src/demo-data` empty, no `api.tmp`); against the stub server of *Approach* with an `--out` copy: a full run replaces `api` and `diff -r` against the committed `api` is empty; a `500` after the first files leaves `api` unchanged and no `api.tmp`; a planted `api.tmp/stale.json` is absent afterwards; `git check-ignore src/demo-data/api.tmp/x.json` exits 0; the swap stands outside the cleanup `catch` (read in the diff) | — |
| AC5 | check: the Tester's stub answers `404` for `statistics`: exit 1 with `GET api/statistics failed: 404 Not Found`, `api` unchanged; a `404` for every shape path: exit 0 and no shape file in `api` | — |
| AC6 | check: the Tester plants, one at a time, in an `--out` copy: `driver@example.com` in an `api` file and in `live/recording.json`, `192.168.1.20`, `10.0.0.1:4812`, `host.192.168.1.20` (each exit 1, the file named); `127.0.0.1`, `0.0.0.0`, `1.2.3.4.5`, `300.1.1.1`, a lap time `1:23.456` (each exit 0) | — |
| AC7 | check: the Tester runs `npm run demo:verify -- --name "Max Kane"` on the committed data: exit 0 and the new success line | — |
| AC8 | check: the Reviewer reads the documentation updates below against the script as built | — |

## Approach

**CI** (`.github/workflows/ci.yml`, `build-frontend`): after `Build`, before `Test`:

```yaml
      - name: Build demo
        run: npm run build:demo
```

Its output overwrites `dist/` of the regular build, which no later step reads. The demo workflow stays as it is.

**Script** (`F1ServerApp/demo/export-demo-data.mjs`), all in the existing file:

- `readOptions`: new boolean option `no-anonymize` (default `false`), returned as `anonymize: values['no-anonymize'] === false`.
- One helper `requireNames(options, allowUnanonymized)` throws the AC2 text when `allowUnanonymized` is false and the
  AC3 text when it is true but the flag is missing, and prints the warning when the flag is given; `main` calls it for
  `verify` (`false`), `record` and `export` (`true`) before the command runs; the two inline warnings go. `verify()`
  itself requires no name, so `record --no-anonymize` and `retime` still end with their check.
- `fetchApi(serverUrl, apiPath, optional)`: the `404` early return applies only when `optional` is true; otherwise a
  `404` falls through to the existing error. `save(apiPath, optional = false)` in `exportApi` passes it on; the two
  shape calls pass `true` under a comment naming why ("not found: no learned outline"). `loadAllSessions` passes
  nothing.
- `toDemoFile(apiPath, folder = 'api')` takes the top folder, so the staging files keep the paths of
  `DemoApiInterceptor`. `exportApi`: `rm` of `api.tmp` first (a leftover), every write (the recording's live session
  data included) into `api.tmp`; the requests and writes in `try`, on any error `rm` of `api.tmp` and rethrow. The
  swap stands **after** that `try`/`catch`, outside the cleanup: `rm` of `api`, `rename` of `api.tmp` to `api`
  (`node:fs/promises`). A failing `rename` leaves `api.tmp` in place and throws
  `Could not replace <out>/api with <out>/api.tmp: <message>; the new export is in api.tmp.` Then `verify` over the
  output folder as today. A failing `verify` leaves the new export in place for inspection; Git holds the old one.
- `verify`: after the name check, a generic check per file: e-mail `/[\w.+-]+@[\w-]+\.[\w.]+/g` (the issue's pattern);
  IPv4 `/(?<!\d|\d\.)(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)/g`, a match counting only when every part is at most 255 and it
  is neither `127.0.0.1` nor `0.0.0.0` (so a longer dotted number is no address). Findings go to the same list:
  `<file> contains the e-mail address "<value>"` / `<file> contains the IPv4 address "<value>"` (value printed so the
  operator finds it; the console is local). Success line:
  `<n> files checked, none of the <m> names and no e-mail or IPv4 address found.`
- Usage text: `--no-anonymize` (`record`, `export`: write without `--name`, not for `verify`) and that `verify` needs
  at least one `--name`. Header comment line for `verify` updated.

**Stub server for the Tester's checks** (scratchpad only, never committed): a Node `http` server answering
`GET /api/<path>` with the file `api/<path lower case>.json` of a copy of the committed data, `404` when missing,
`sessions?pageIndex=…` from `sessions.json` paged like `SessionsController`, plus switches for one forced `404` or
`500` path. A full run against it also shows that only shape paths are missing from the committed data (fact 4).

Layout of the new console lines: as above; no other layout.

Early draft PR: no

## Options considered

- **Request the newest shape only for tracks with `hasShape`** (#785) and make its `404` an error — lost: the per-game
  shape endpoint stays optional anyway, so the gain is one route, bought with a dependency on a list field
  ([0025](../../docs/decisions/0025-the-demo-data-script-fails-closed.md)).
- **Run `verify` on `api.tmp` before the swap** — lost: its findings would name files that the failure handling then
  deletes, and the recording time check reads `live/` of the output folder; Git restores the old export.
- **A Vitest spec scanning `src/demo-data` for addresses on every pull request** — lost: the regular expressions would
  exist twice (TypeScript and the script, the split 0020 rejected), and the issue asks for the check in `verify`.
- **Keep the warnings** — lost: the gap the issue reports (0025).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| CI | `.github/workflows/ci.yml` | step `Build demo` |
| `F1ServerApp` | `demo/export-demo-data.mjs` | *Approach* |
| `F1ServerApp` | `README.md` | demo workflow |
| `F1ServerApp` | `.gitignore` | `/src/demo-data/api.tmp/` (a leftover of an interrupted export is never committed) |

## Signatures (for the Dev's skeleton)

None: the change adds no API; the script's functions are internal to it and no test calls them.

## Test files

None: no test file is written (0020).

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: `F1ServerApp/demo/export-demo-data.mjs`, a hand-run Node script without a
test runner, in no coverage measure (0020); no exclusion to add.

## Areas

- `docs/areas/web-app.md` (+90 words), *Demo build*: the last bullet gains the rules of AC2–AC6 (names required,
  `--no-anonymize`, the address check with its two exceptions, the staged export, `404` only optional on the two shape
  routes); *Related decisions* gains 0025.

## Documentation updates

All by the Dev in step 6, against the script as built:

- `F1ServerApp/.gitignore` (Dev, with the script): a line `/src/demo-data/api.tmp/` under a comment naming the demo
  export's staging folder.
- `F1ServerApp/README.md`, *Demo (GitHub Pages)*: `--no-anonymize` for `record`/`export`; step 5: `verify` needs at
  least one `--name` and also rejects e-mail and IPv4 addresses, and a leftover `src/demo-data/api.tmp` of an
  interrupted export is ignored by Git but deleted before `npm run start:demo` (a local demo build copies it); step 4: the previous export stays until every request
  succeeded, and a `404` outside the track shape routes stops the export; `retime` needs no name; CI builds the demo on
  every pull request.
- `docs/ARCHITECTURE.md`: the *Static demo without a server* paragraph (lines 340–354): one sentence that the script
  fails instead of writing unchecked or incomplete data, linking 0025 and *Demo build*; the `build-frontend` bullet
  (lines 398–401): it also runs `npm run build:demo`, so a change that breaks only the demo fails the pull request; the
  *Demo* bullet (422–426) unchanged.
- `.squad/stack.md`, *Frontend* table: a row *Frontend demo build* with the command `npm run build:demo` after *Frontend build* — the Dev reports the text, the orchestrator writes it (`team.md`, *Files*).
- `docs/areas/web-app.md`: *Areas*.

Enumeration sweep: "demo" and `build:demo` in `docs/ARCHITECTURE.md`, `docs/areas/*.md`, `README.md`,
`docs/CONTRIBUTING.md` (164: demo workflow on release, unchanged), `.squad/project.md` (95, unchanged),
`.squad/stack.md` (*Frontend* table, above). PR template: no changelog file; the release-notes label is the
orchestrator's.

## Architecture check

No guarantee of `.squad/project.md` is touched. The demo stays a DI swap; no demo code enters the regular build or the
Docker image (fact 9). The CI job keeps its matrix, flags and `contents: read`.

## Security considerations

- [x] No limits on parsed input: the script reads the server's JSON and the committed files, unchanged.
- [x] Exceptions reaching the operator: the AC2/AC3 texts, `GET api/<path> failed: <status> <text>`, Node's `fetch
  failed` for an unreachable server, file-system errors of `rm` with their message, the swap's `Could not replace …`
  text of *Approach*, and `The demo data is not
  anonymized.` after the findings. The console is the operator's own; nothing is published.
- The CI step runs repository code already run by `npm run build` with the same installed dependencies
  (`--ignore-scripts` unchanged); no secret is in scope of the job.

## Decision records

- `docs/decisions/0025-the-demo-data-script-fails-closed.md` (Proposed)

## Out of scope / follow-ups

- Running `verify` in CI (a Vitest scan of the committed data): not asked; see *Options considered*.
- Follow-up issue (Security note 2, for the orchestrator to create): title `Demo: find non-ASCII e-mail domains and
  IPv6 addresses in demo:verify`; body: `verify` in `F1ServerApp/demo/export-demo-data.mjs` matches e-mail addresses
  with an ASCII-only pattern (`a@bücher.de` is not found, `jörg@example.de` only as `rg@example.de`) and looks for no
  IPv6 literal (`fe80::1`, `2001:db8::42`). Extend the e-mail pattern to Unicode letters (`[\p{L}\p{N}_-]`, flag `u`)
  and add an IPv6 check with exceptions for `::1` and `::`, keeping the committed demo data clean; document both in
  `docs/areas/web-app.md` (*Demo build*) and `F1ServerApp/README.md`. Follow-up of #698.

## Challenge

The Devil's Advocate raised two minor objections; both are accepted.

1. **Swap outside the cleanup `catch`** (minor) — accepted: *Approach* puts `rm` of `api` and the `rename` after the
   `try`/`catch` that deletes `api.tmp`, and a failing `rename` keeps `api.tmp` and names it in its error; AC4's check
   row has the Reviewer confirm the placement in the diff.
2. **A leftover `api.tmp` committed or published** (minor) — accepted: `F1ServerApp/.gitignore` gains
   `/src/demo-data/api.tmp/` (Dev) and the README's commit step says so and to delete it before a local demo build; the
   Pages build runs on a clean checkout, so an ignored folder never reaches it. AC4's check row adds `git check-ignore`.

## Security review

Security approved the plan with two non-blocking notes.

1. **IPv4 after a letter and a dot is missed** (fix now) — fixed: *Approach* uses
   `/(?<!\d|\d\.)(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)/g` and AC6 gains `host.192.168.1.20` (exit 1). The pattern appears
   nowhere else in the plan or in decision record 0025, which names no pattern.
2. **Non-ASCII e-mail domains and IPv6 are not found** — decided: a follow-up issue (*Out of scope / follow-ups*). The
   issue fixes the e-mail pattern word for word and asks for IPv4 only, the committed data is clean (fact 7), and the
   check is a safety net beside the `--name` replacement, so widening it is new scope with its own cases and
   documentation, not a defect of this plan.
