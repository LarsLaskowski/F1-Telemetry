# 0026: Releases publish from least-privilege jobs behind the `release` environment

- **Status:** Proposed
- **Date:** 2026-12-16
- **Area:** —
- **Source:** Issue #801
- **Supersedes:** —

## Context

`.github/workflows/release.yml` ran as one job with a `contents: write` token for every step: the backend restore,
build and tests (NuGet packages, MSBuild targets, test code) ran with a token that could push branches and change
releases, the token stayed in `.git/config` after the checkout, and the Docker Hub credentials were plain repository
secrets that any job of any workflow run could read. `docs/CONTRIBUTING.md` says a release is a tag on `main`, but
nothing checked it. A `push: tags` run uses the workflow file of the tagged commit, so a check inside the workflow
only catches a mistake (a release drafted on another branch); who may create a `v*` tag is decided by the tag
ruleset (only administrators), and who may read the Docker Hub secrets by the environment's protection rules,
both repository settings.

## Options considered

1. **Three jobs: `test` → `images` → `github-release`** — the tests and the `main` check run with `contents: read`
   and no secret; only `images` runs in environment `release` and logs in to Docker Hub; only `github-release`, which
   checks out nothing and runs no repository code, holds `contents: write`. More YAML and a job output for the version.
2. **One job, token and secrets narrowed per step** — a job-level token cannot be narrowed per step, and the Docker
   login writes the credentials for every later step; rejected.
3. **`main` check through the API** (`compare/main...<sha>`) instead of `git merge-base --is-ancestor` on a full
   checkout — no history needed, but one more network call and a status string to interpret; the full checkout
   already holds `origin/main` without any credential, so the local check was chosen.
4. **Sign the images with cosign now** — adds `id-token: write` to the job that runs the image builds and needs an
   operator procedure to verify signatures; deferred to a follow-up issue. The BuildKit provenance and SBOM
   attestations are added now.

## Decision

Option 1 with the local `main` check: the release workflow grants no permission at workflow level, fails before
building or publishing when the tagged commit is not contained in `main`, pushes both images with `provenance:
mode=max` and `sbom: true` from the `release` environment, and creates the GitHub Release last in the only job with
`contents: write`. The flow is described in [`ARCHITECTURE.md`](../ARCHITECTURE.md#cicd--releases).

## Consequences

- The secrets are protected only once the maintainer moves `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN` into the
  `release` environment and limits its deployments to `v*.*.*` tags (manual steps listed in the pull request); until
  then GitHub creates the environment on first use and the repository secrets keep the release working.
- A failure in `github-release` leaves pushed images without an updated release text; re-running that job fixes it.
- The provenance attestation (`mode=max`) records every build argument, so a secret must never be passed as one.
- Image signing stays open in a follow-up issue, and so does pinning the SBOM generator that `sbom: true` pulls by a
  mutable tag (it can falsify only the SBOM).
- The `main` check runs after the maintainer has published the GitHub Release; a tag not on `main` fails the workflow
  before any image is pushed, but that release stays.
