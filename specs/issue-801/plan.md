# Plan: Harden GitHub Actions workflows (permissions, secrets, pinning, release protection)

Source: Issue #801
Tier: security — the change narrows CI token permissions, removes `SONAR_TOKEN` from the environment of the build and test steps and changes the trust of the release (environment, `main` check, provenance), all security controls of the build and release.
Security areas touched: CI workflows (`.github/workflows/*.yml`: token permissions, `SONAR_TOKEN` and Docker Hub secrets, action pins, release trust and provenance); repository review configuration (new `.github/CODEOWNERS`); the CI dependency install (`npm ci` flags) and the CI SonarScanner tool (`.config/dotnet-tools.json`)

## Problem / root cause

The issue lists 13 hardening gaps; each is confirmed against the workflows on `6d94c4c` (*Verified facts*). In short:
`release.yml` runs restore/build/test with a `contents: write` token (lines 8-9) and Docker Hub secrets as plain
repository secrets (56-60) with no check that the tag is on `main`; `ci.yml` exposes `SONAR_TOKEN` to every step of
`sonar-analyze` (75-82) and installs an unpinned, forever-cached scanner (107-119); `codeql.yml` uses a mutable tag
(29, 44) and workflow-level write permissions (11-13); `notify-website.yml` has no `permissions` (whole file) and
builds JSON by interpolation (21); five checkouts keep credentials; no job has a timeout; release images carry no
SBOM/max provenance; `npm ci --force` in `ci.yml` 226 and `demo.yml` 51; no `CODEOWNERS` while the `main` ruleset
requires code-owner review.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Every action except `github/codeql-action/{init,analyze}@v4.39.5` is pinned to a 40-hex SHA with a version comment | `grep -n "uses:" .github/workflows/*.yml` filtered by `@[0-9a-f]{40} # v`: only `codeql.yml` 29, 44 remain | confirmed |
| 2 | `v4.39.5` of `github/codeql-action` is an annotated tag on commit `915412ff23e8b7659517e607487dbeae018f2934` | `git ls-remote https://github.com/github/codeql-action 'refs/tags/v4.39.5*'`: tag object `e274593e…`, `^{}` → `915412ff23e8b7659517e607487dbeae018f2934` | confirmed |
| 3 | Checkouts without `persist-credentials: false`: `ci.yml` `build-test` (20), `sonar-analyze` (91), `build-frontend` (208); `codeql.yml` (21); `demo.yml` (28); `release.yml` (24) | file reading; `decision-records` (187) and `fork-scope.yml` (30) already set it | confirmed |
| 4 | No job in any workflow has `timeout-minutes` | `grep -rn timeout-minutes .github/workflows` → no hit | confirmed |
| 5 | `ci.yml` has no workflow-level `permissions`; all four jobs set their own; `notify-website.yml` has none at all | file reading | confirmed |
| 6 | The `main` ruleset (`main-Protection`) requires the checks `Build Angular app (Node.js 24)`, `Build Angular app (Node.js 26)`, `Decision records`, `Scope of a fork pull request`, code-owner review with 0 required approvals, and lets the repository roles maintain, write and admin bypass it | `gh api repos/LarsLaskowski/F1-Telemetry/rules/branches/main`, `…/rulesets/18473005` | confirmed |
| 7 | A tag ruleset already restricts creation, update and deletion of `refs/tags/v*` to administrators — the issue's manual step "add a tag ruleset" is already done | `gh api …/rulesets/25102555` (`tag-Protection`, bypass: admin only); the issue's claim that it is missing is refuted | confirmed |
| 8 | No `CODEOWNERS` exists (`/`, `/.github/`, `/docs/`) | `ls`; `grep -rl CODEOWNERS` → none | confirmed |
| 9 | `.config/dotnet-tools.json` pins `dotnet-sonarscanner` `12.1.0` with `rollForward: false`, the same roll-forward behavior as today's `--tool-path` install, so the runner that runs today's scanner runs the pinned one | to verify: the draft PR's `sonar-analyze` run starts the pinned scanner (orchestrator, *Early draft PR*); so far: file reading, package `tools/netcoreapp3.1` in `Packaging/NuGet/dotnet-sonarscanner.nuspec` at tag `12.1.0.12898` | unverified |
| 10 | The scanner's `begin` step writes no `sonar.token` into its configuration file, so the build and test steps between `begin` and `end` do not get the token from disk | SonarScanner source at tag `12.1.0.12898`: `AnalysisConfigProcessorBase.AddSetting` skips `ContainsSensitiveData()`; `SonarProperties.SensitivePropertyKeys` contains `sonar.token` (source read) | confirmed |
| 11 | The secrets context is not allowed in a step's `if:`, so the skip needs a step output | GitHub Actions expression contexts (step `if` allows `env`, `steps`, not `secrets`); the current workflow works around it through job `env` | confirmed |
| 12 | `actions/checkout` with `fetch-depth: 0` fetches all branches and tags, so `origin/main` exists after it without further fetch or credential | `actions/checkout` source at `v7.0.1` (commit `3d3c42e5…`, the pinned one): `git-source-provider.ts` 188-190 uses `getRefSpecForAllHistory` for `fetchDepth <= 0`, whose refspec is `+refs/heads/*:refs/remotes/origin/*` plus tags (`ref-helper.ts` 70) | confirmed |
| 13 | A `push: tags` run uses the workflow file of the tagged commit, so the `main` check only catches mistakes; the protection against a malicious writer is the tag ruleset (#7) and the environment's protection rules | GitHub *Events that trigger workflows* (`push`: `GITHUB_SHA`/`GITHUB_REF` of the pushed ref, workflow from that commit) | confirmed |
| 14 | The maintainer publishes the GitHub Release by hand (which creates the tag); `release.yml` then updates that release's text | `gh api …/releases`: v1.19.1/v1.19.0/v1.18.7 authored by the maintainer before the release run started | confirmed |
| 15 | The web app image builds with plain `npm ci` on `node:26-alpine`, last succeeded in the v1.19.1 release run | `F1ServerApp/Dockerfile` line 14; release run `46933787348` success | confirmed |
| 16 | `npm ci --ignore-scripts` without `--force` succeeds for `F1ServerApp` on Node.js 24 and 26 with today's lock file | to verify: the draft PR's `build-frontend` matrix on Node.js 24 and 26 (orchestrator, *Early draft PR*); the Dev's local run on the session's Node.js 22 is indicative only | unverified |
| 17 | `toJSON()` of a string yields a quoted, escaped JSON string literal, evaluated after YAML parsing | GitHub expression functions (`toJSON`) | confirmed |
| 18 | Recent durations: CI 3-4 min, CodeQL 3-5 min, release 3-5 min, demo 1 min | `gh api …/actions/workflows/<wf>/runs?status=success` | confirmed |
| 19 | GitHub creates a missing environment on first reference, and repository secrets stay readable from a job that runs in an environment | GitHub docs *Managing environments for deployment* (read, not run) | confirmed |
| 20 | The repository is public: `git fetch` of it needs no credential | `gh api repos/LarsLaskowski/F1-Telemetry --jq .visibility` → `public` | confirmed |

Related defects found, outside the workflow files (repository settings; listed for the maintainer in the PR description,
not changed here): `Build & Test` and `SonarQube Analysis` are no required checks although `docs/ARCHITECTURE.md` calls
`build-test` "the job that gates the PR"; the write role can bypass the `main` ruleset, which voids code-owner review
for writers.

## Acceptance criteria

- AC1: Every workflow sets `permissions` at workflow level (`{}` where its jobs differ), every job has only the
  permissions it needs, and `contents: write` exists only on the job that creates the GitHub Release, which checks
  out and runs no repository or dependency code.
- AC2: In `release.yml` the tests run before any image is pushed, the image push runs in environment `release`, and
  the workflow fails before building or publishing when the tagged commit is not contained in `main`.
- AC3: `SONAR_TOKEN` is in the environment of the *Begin* and *End SonarQube analysis* steps and of the one check
  step only; the job still skips all SonarQube work (tool restore, restore, build, test, begin, end) when it is empty.
- AC4: Every third-party action, `github/codeql-action` included, is pinned to a full commit SHA with a version
  comment.
- AC5: Every `actions/checkout` step sets `persist-credentials: false`.
- AC6: `notify-website.yml` has `permissions: {}` and sends a JSON-encoded payload with the unchanged fields `repo`
  and `tag`.
- AC7: CI runs the SonarScanner pinned in `.config/dotnet-tools.json`; no unpinned install and no scanner cache remain.
- AC8: Every job has `timeout-minutes`.
- AC9: Both release images are built with `provenance: mode=max` and `sbom: true`.
- AC10: `npm ci` runs without `--force` in `ci.yml` and `demo.yml` when both Node.js versions of the matrix pass
  without it; otherwise `--force` stays and the comment names the peer range that needs it.
- AC11: `.github/CODEOWNERS` exists and assigns `/.github/` and the Docker and build configuration to the maintainer.
- AC12: `docs/ARCHITECTURE.md` (*CI/CD & releases*) and `docs/CONTRIBUTING.md` (*Versioning and releases*) describe
  the changed release flow (jobs, environment, `main` check, attestations) and the CI changes.
- AC13: No job of `ci.yml`, `codeql.yml` or `fork-scope.yml` changes its id or `name:`, so the required checks of the
  `main` ruleset (fact 6) keep their names.

## Tests per criterion

None: every criterion is verified under *Verification without tests*.

## Verification without tests

The change touches no production or test code: steps 4 (*Skeleton*), 5 (*Tests first*) and the *Coverage gate* are
not applicable. All files pass the *Analyzer gate* (actionlint, shellcheck on the `run:` blocks) in step 7.

- AC1: check: Reviewer and Security read every `permissions` block; `grep -n "contents: write" .github/workflows/*.yml`
  hits only `release.yml` job `github-release`, which has no `actions/checkout`.
- AC2: check: Reviewer and Security read the `needs:` chain `test` → `images` → `github-release` and `environment:
  release` on `images`. The Dev runs the check command in a scratch clone against a commit on `origin/main` (exit 0)
  and one only on a branch (exit 1) and reports both. after merge: the maintainer confirms on the next release that
  the three jobs ran in order (verification issue, step 10).
- AC3: check: `secrets.SONAR_TOKEN` appears exactly three times in `ci.yml`, each under a step-level `env:` (the check
  step, *Begin*, *End*), and no job-level `env:` holds it (Dev, Reviewer); CI:
  the draft PR's `sonar-analyze` runs all steps and reports to SonarQube Cloud (orchestrator, `sonar-check.py pr <n>`);
  a Dependabot or fork run skips them (read by the Reviewer).
- AC4: check: `grep -n "uses:" .github/workflows/*.yml | grep -Ev "@[0-9a-f]{40} # v"` prints nothing (Dev, Reviewer).
- AC5: check: every `actions/checkout` step has `persist-credentials: false` (count of `uses: actions/checkout` equals
  count of `persist-credentials: false`, Dev, Reviewer); CI: `build-test`, `sonar-analyze`, `build-frontend` and CodeQL
  green on the draft PR.
- AC6: check: Reviewer reads the payload expression; after merge: the website rebuild on the next published release
  (maintainer, verification issue).
- AC7: check: no `dotnet tool update`, no `cache-sonar-scanner`, no `runner.temp }}/scanner` left in `ci.yml`; CI:
  the draft PR's `sonar-analyze` log shows `dotnet-sonarscanner` 12.1.0.
- AC8: check: every job id has a `timeout-minutes` (Reviewer reads all 12 jobs).
- AC9: check: Reviewer reads both `build-push-action` steps; after merge: the maintainer runs `docker buildx imagetools
  inspect networlddev/f1-telemetry:<version> --format '{{ json .Provenance }}'` (and `.SBOM`, same for the web app)
  on the next release (verification issue).
- AC10: CI: the draft PR's `Build Angular app (Node.js 24)` and `(Node.js 26)`; the Dev runs `npm ci --ignore-scripts`
  in `F1ServerApp` on the session's Node.js first. When either matrix job fails without `--force`, the Dev restores it
  in both workflows and names the failing peer range in the comment (fail closed: no required check stays red).
- AC11: check: Reviewer reads `.github/CODEOWNERS`; after merge GitHub shows no CODEOWNERS error on the file page
  (maintainer).
- AC12: check: Reviewer reads both sections against the workflows as built.
- AC13: check: `git diff origin/main -- .github/workflows/ci.yml .github/workflows/codeql.yml .github/workflows/fork-scope.yml`
  changes no job id and no `name:` line of a job (Reviewer); CI: the required checks report under their names on the
  draft PR.

## Approach

Early draft PR: yes

All edits are the Dev's. Pins stay as they are; nothing in the YAML expands a `github.event.*` value in `run:`.

**Rule for permissions (AC1).** A workflow whose jobs need different permissions sets `permissions: {}` at workflow
level and each job its own; `demo.yml` and `fork-scope.yml` keep their workflow-level read permissions (explicit and
minimal; `demo` `deploy` overrides them), `fork-scope.yml` otherwise gets only its timeout.

**`release.yml` (AC1, AC2, AC5, AC8, AC9)** — workflow `permissions: {}`, the `env:` block of repositories unchanged,
three jobs:

1. `test` (name `Test`, `contents: read`, `timeout-minutes: 30`): checkout with `persist-credentials: false` and
   `fetch-depth: 0`; then, before setup-dotnet, a step *Check that the tag is on main*:
   `if ! git merge-base --is-ancestor HEAD origin/main; then echo "::error::The tagged commit is not contained in main; no image is pushed."; exit 1; fi`
   (`HEAD` is the checked-out tagged commit; a missing `origin/main` makes `git` exit 128, which also fails the step);
   then setup-dotnet, restore, build, test as today.
2. `images` (name `Build & push images`, `needs: test`, `environment: release`, `contents: read`,
   `timeout-minutes: 60`, `outputs: version: ${{ steps.version.outputs.version }}`): checkout with
   `persist-credentials: false`, *Derive version from tag*, Docker Hub login, base digests, buildx, both
   `build-push-action` steps as today plus `provenance: mode=max` and `sbom: true`.
3. `github-release` (name `Create GitHub Release`, `needs: images`, `contents: write`, `timeout-minutes: 10`): no
   checkout, only `softprops/action-gh-release` with the body taking `${{ needs.images.outputs.version }}`.

Runtime details no one can verify before a release (each fails closed): `origin/main` present after `fetch-depth: 0`
(fact 12 from the source — absent → exit 128, no image is pushed); `softprops/action-gh-release` without a checkout (fails after the
images are pushed — the maintainer re-runs the job, record 0026); the environment created on first use (fact 19).

**`ci.yml` (AC1, AC3, AC5, AC7, AC8, AC10, AC13)** — workflow `permissions: {}`; job ids and names unchanged.
- `build-test` (30 min), `decision-records` (10), `build-frontend` (20), `sonar-analyze` (45); checkouts of
  `build-test`, `sonar-analyze`, `build-frontend` get `persist-credentials: false` (`sonar-analyze` keeps
  `fetch-depth: 0`).
- `sonar-analyze`: drop the job `env:`; its comment moves to the new first step *Check SonarQube token* (`id: sonar`,
  step `env: SONAR_TOKEN: ${{ secrets.SONAR_TOKEN }}`, run
  `if [[ -n "$SONAR_TOKEN" ]]; then echo "enabled=true" >> "$GITHUB_OUTPUT"; else echo "enabled=false" >> "$GITHUB_OUTPUT"; fi`
  — `[[ ]]` for `shelldre:S7688`, the value never printed). Every `env.SONAR_TOKEN != ''` becomes
  `steps.sonar.outputs.enabled == 'true'` (the *End* step keeps `!cancelled() &&`).
- Delete *Cache SonarQube Cloud scanner* and *Install SonarQube Cloud scanner*; add *Restore the SonarQube Cloud
  scanner* (`if` enabled, `run: dotnet tool restore`) after setup-dotnet. *Begin* and *End* call
  `dotnet tool run dotnet-sonarscanner begin …` / `… end …` with the same arguments, each with step-level
  `env: SONAR_TOKEN: ${{ secrets.SONAR_TOKEN }}`. The `~/.sonar/cache` step stays. Update the comment above *Restore*
  ("skipped … when SONAR_TOKEN is empty" → when the check step found no token).
- `npm ci --ignore-scripts` without `--force` (AC10, fallback as in *Verification without tests*); the comment drops
  the `--force` sentence and keeps the lock-file and `--ignore-scripts` rationale.

**`codeql.yml` (AC1, AC4, AC5, AC8)** — workflow `permissions: {}`; job `analyze` gets `contents: read`,
`security-events: write`, `timeout-minutes: 60`; checkout `persist-credentials: false`; both actions
`github/codeql-action/init@915412ff23e8b7659517e607487dbeae018f2934 # v4.39.5` and `…/analyze@<same> # v4.39.5`.

**`demo.yml`** — `build`: `timeout-minutes: 20`, checkout `persist-credentials: false`, `npm ci --ignore-scripts` as in
`ci.yml`; `deploy`: `timeout-minutes: 10`. **`fork-scope.yml`** — `scope`: `timeout-minutes: 10` only.
**`notify-website.yml` (AC6)** — `permissions: {}`, `dispatch`: `timeout-minutes: 5`, and
`client-payload: '{"repo": ${{ toJSON(github.repository) }}, "tag": ${{ toJSON(github.event.release.tag_name) }}}'`.

**`.github/CODEOWNERS` (AC11)** — a header comment ("Changes to CI, repository configuration and the build need the
maintainer's review.") and one line per pattern, owner `` `@LarsLaskowski` `` (written without backticks in the file):
`/.github/`, `/.config/`, `/Dockerfile`, `/.dockerignore`, `/F1ServerApp/Dockerfile`, `/F1ServerApp/.dockerignore`,
`/Directory.Build.props`, `/Directory.Packages.props`, `/global.json`, `/F1ServerApp/package.json`,
`/F1ServerApp/package-lock.json`, `/F1ServerApp/nuget.config`, `/nuget.config` (the server image restores with it),
`/F1ServerApp/conf/` and `/F1ServerApp/docker_entrypoint.sh` (nginx configuration and entry point of the web app
image), `/F1ServerApp/Directory.Build.props`, `/F1ServerApp/Directory.Packages.props`. Every path exists on `6d94c4c`.

Layout free for the Dev; no user-visible output.

## Options considered

- Release split — see record 0026 (three jobs chosen; one job narrowed per step rejected; cosign deferred).
- `main` check by `git fetch origin main` (the issue's example) instead of `fetch-depth: 0` — one more network call
  for the same ref; rejected. Through the compare API — record 0026.
- SonarQube skip through `if: secrets.SONAR_TOKEN` — not allowed in a step `if` (fact 11); a check step it is.
- `notify-website` payload built with `jq -n --arg` in an extra step — same result, one more step and a shell;
  `toJSON()` chosen.
- CODEOWNERS catch-all `*` — the maintainer is the only one who merges, so it adds nothing for fork pull requests
  beyond today and makes every outside change wait for code-owner review; the issue leaves it to the maintainer and
  names the paths above as the minimum, so no catch-all.
- Timeouts tighter than the issue's suggestions (runs take 1-5 min, fact 18) — a cold cache and a slow runner need
  headroom; the issue's values kept.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| CI | `.github/workflows/release.yml` | three jobs, `main` check, environment, attestations |
| CI | `.github/workflows/ci.yml` | permissions, Sonar token scope and pinned scanner, credentials, timeouts, npm flags |
| CI | `.github/workflows/codeql.yml` | SHA pins, job permissions, credentials, timeout |
| CI | `.github/workflows/demo.yml`, `fork-scope.yml`, `notify-website.yml` | timeouts, credentials, npm flags; permissions and payload (`notify-website`) |
| Repository | `.github/CODEOWNERS` (new) | code owners |

## Signatures (for the Dev's skeleton)

None: no API changes, no skeleton.

## Test files

None. Existing test call sites: none. Files no unit test can cover: the workflows and `CODEOWNERS` — YAML and
configuration outside every coverage measure, verified as in *Verification without tests*.

## Areas

none — the release process is no area (`docs/areas/README.md`); `docs/areas/deployment.md` already points to
`ARCHITECTURE.md` for how images are built and released.

## Documentation updates

Written by the Dev once the workflows are final, against them.

- `docs/ARCHITECTURE.md`, *CI/CD & releases*: the `sonar-analyze` bullet — the token is no longer in the environment
  of the restore, build and test steps, only of the begin/end steps (never worded as "build or test code cannot reach
  it"), skip decided by a check step, scanner from the tool manifest; the `build-frontend` bullet — the npm flags as built
  (AC10 outcome; the "demo workflow uses the same flags" and Docker `npm ci` sentence kept true); a new bullet after
  the workflow list: every workflow sets its permissions explicitly, every checkout drops its credentials, every job
  has a timeout, every action is pinned to a commit SHA; the *Release* bullet — jobs `test` → `images` →
  `github-release`, the `main` check before anything is built, the `release` environment holding the Docker Hub
  secrets, provenance (`mode=max`) and SBOM attestations on both images, `contents: write` only for the release job,
  link to record 0026; "The job finishes by creating a GitHub Release" → the last job creates or updates it; a tag
  not on `main` fails the workflow and no image is pushed (the GitHub Release the maintainer published stays).
- `docs/CONTRIBUTING.md`, project block `releases`: the tag must be on `main` (otherwise the workflow fails and no
  image is pushed), images
  are published from the `release` environment with provenance and SBOM attestations, then the GitHub Release.
- `.squad/stack.md` (+0 words), *Frontend* table, *Frontend restore*: the command as built (without `--force` when AC10
  dropped it, and without its parenthesis); the Dev reports the exact text, the orchestrator writes it.
- PR description (orchestrator, step 10): the manual steps — create environment `release`, move `DOCKERHUB_USERNAME`
  and `DOCKERHUB_TOKEN` into it and delete the repository secrets, limit its deployments to tags `v*.*.*` (optionally
  required reviewers), keep the Docker Hub token a repository-scoped access token; the tag ruleset exists already
  (fact 7); the related settings findings of *Verified facts*; and verbatim:
  `- With `.github/CODEOWNERS` naming only the maintainer, a pull request the maintainer opens that touches a
  code-owned path merges only through the ruleset bypass (GitHub does not count an author's own approval); keep the
  administrator bypass of `main-Protection` when removing the write role's.` Label `security`.

## Architecture check

The guarantee "the `vX.Y.Z` tag is the only source of the version" (`.squad/project.md`) is kept: the version is still
derived from `GITHUB_REF_NAME` in the job that builds the images. The release still retests the backend before
anything is published and still has no SonarQube step; `build-test` stays independent of SonarQube. No other
guarantee is touched. `docs/ARCHITECTURE.md` changes as listed above and links record 0026.

## Security considerations

- [x] No limits: no parsed input.
- [x] No exception reaches a user; the only new message is the `main` check's `::error::` line, quoted in *Approach*.
- The `main` check guards against mistakes only (fact 13); the real gates are the tag ruleset and the environment's
  protection rules, both repository settings outside the diff.
- `provenance: mode=max` publishes every build argument; today's are base digests and the version, never a secret.
- The `images` job still holds the Docker Hub credentials while the Dockerfiles run `dotnet restore`/`npm ci`; those
  run inside BuildKit containers, which do not see the runner's Docker config.
- The *Build* and *Test* steps of `sonar-analyze` no longer have `SONAR_TOKEN` in their environment, but code they
  run can still alter the scanner, its engine cache or the JDK that the *End* step runs with the token; the change
  reduces the token's exposure, it does not isolate it.
- `sbom: true` makes BuildKit pull its SBOM generator image by a mutable tag on every release; it can falsify only the
  SBOM, not the image. Pinning it by digest is a follow-up issue (*Security review*).

## Decision records

- `docs/decisions/0026-releases-publish-from-least-privilege-jobs.md` (Proposed)

## Challenge

Devil's Advocate: no major objection; the four minor ones, all accepted:

1. CODEOWNERS makes every maintainer-authored PR on an owned path merge only through the admin bypass — accepted: the
   PR description says so in Security's wording (finding 3 below), including that the administrator bypass stays when
   the write role's is removed.
2. Step-level `SONAR_TOKEN` narrows, does not isolate — accepted: the `ARCHITECTURE.md` bullet says the token is no
   longer in the environment of the restore, build and test steps, never that their code cannot reach it; a *Security
   considerations* bullet states the limit.
3. AC3's grep fails on the `run:` lines — accepted: the check counts `secrets.SONAR_TOKEN` (three, each under a
   step-level `env:`, none in a job `env:`).
4. "nothing is published" is false (the GitHub Release exists, `notify-website` has run) — accepted: the error text is
   `::error::The tagged commit is not contained in main; no image is pushed.`, the documents use the same wording.

## Security review

1. BLOCKING, CODEOWNERS misses Docker/build configuration — resolved: `/nuget.config`, `/F1ServerApp/conf/`,
   `/F1ServerApp/docker_entrypoint.sh`, `/F1ServerApp/Directory.Build.props` and `/F1ServerApp/Directory.Packages.props`
   added (*Approach*); all exist.
2. Tier line and token-exposure bullet — fixed now: the tier line names the removal of `SONAR_TOKEN` from the build and
   test steps' environment; the bullet is in *Security considerations* verbatim.
3. Code-owner bypass in the PR description — fixed now: verbatim under *Documentation updates* (PR description).
4. Unpinned SBOM generator — follow-up issue (*Out of scope*): it can falsify only the SBOM, AC9 stays as the issue
   states it, and a digest pin needs its own update path, which Dependabot does not provide; deciding that is its own
   change. Noted in *Security considerations* and record 0026.

## Out of scope / follow-ups

- Follow-up issue (orchestrator, step 10): "Sign the release images with cosign" — keyless signing of both images by
  digest (`sigstore/cosign-installer` pinned, `id-token: write` only on the signing job) and an operator section on
  verifying signatures; references #801 and record 0026.
- Follow-up issue (orchestrator, step 10): "Pin the SBOM generator of the release image builds" — replace `sbom: true`
  by `attests: type=sbom,generator=docker/buildkit-syft-scanner@sha256:<digest>` on both `build-push-action` steps and
  decide how the digest stays current (Dependabot does not read it); references #801.
- Repository settings outside the PR (PR description): the manual steps above, `Build & Test` as a required check,
  the write role's bypass of the `main` ruleset (keeping the administrator bypass).
- Unchanged by the Product Manager's decision: the `pull_request_target` setup of `fork-scope.yml`, `demo.yml`'s
  `workflow_dispatch`, the Dependabot condition in `ci.yml`.
