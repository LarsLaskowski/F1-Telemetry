## Lead result for issue #798, mode plan

**Tier: `patch/security`.** The change is three lines in one lockfile entry. It changes no logic, adds no dependency and changes no permission or schema. It is a `patch`, but a dependency and build input (`F1ServerApp/package-lock.json` is copied into the Docker build stage and run there with `npm ci`) makes it `patch/security`. The review round is `squad-security` in mode `diff`. There is no `plan.md`, plan challenge, Security plan review, skeleton, tests-first step, Code Officer or step 9.

**Security areas touched:** a dependency and the Docker build input (`F1ServerApp/package-lock.json`). None of the areas listed in `.squad/project.md` is touched.

**Grouping:** one issue, nothing to group.

### Verified facts
1. **Lockfile entry, verified.** `F1ServerApp/package-lock.json` (lockfileVersion 3, LF line endings) has exactly one `node_modules/css-what` entry, at lines 4699–4711. It holds version `8.0.0`, `"dev": true`, no `dependencies`, and engines `node >=20.19.0`. There is no nested copy.
2. **Correction to the issue, verified.** css-what is not only a dependency of `css-select@7.0.0` (range `^8.0.0`, line 4686). `beasties@0.5.5` also depends on it directly (range `^8.0.0`, line 4387). Both ranges accept 8.1.0, so neither parent changes and `package.json` does not change.
3. **Registry metadata, verified with `npm view css-what@8.1.0`.** Version 8.1.0 exists and is the latest; it was published 2026-12-02. It has no dependencies and no peer dependencies, and the same engines `node >=20.19.0`. Tarball `https://registry.npmjs.org/css-what/-/css-what-8.1.0.tgz`, integrity `sha512-P7VMq265N8+Qgb8o6dPpyGgq4oPa8kLaLKOadQva5Tk+JwPALXRh9TIqN3U4moxXJIUFrMFbgqg9D54FuWpGgQ==`.
4. **Where css-what runs, verified by reading.** It does not ship in the runtime image: the `F1ServerApp/Dockerfile` runtime stage copies only `dist/f1-server-app/browser`. But it does run during the build stage. `npm ci` installs dev dependencies, and `npm run build` uses the production configuration, whose default optimization includes critical-CSS inlining through beasties. There css-what parses only the app's own stylesheets, so the issue's "does not ship" holds, but "build-time only" is the precise wording.

### Options considered
- **Hand edit of the three lines (chosen).** It is deterministic, and `npm ci` checks the integrity.
- **`npm update css-what --package-lock-only` (rejected).** It may re-resolve or re-format other entries, which the reviewer would then have to tell apart. The orchestrator may still use it only if the resulting diff is exactly the three lines below.
- **`npm install css-what@8.1.0` or an `overrides` entry (rejected).** Either would change `package.json`, which the issue rules out, and neither is needed because both parent ranges already accept 8.1.0.

### Exact edits (orchestrator)
`F1ServerApp/package-lock.json`, entry `"node_modules/css-what"` (lines 4700–4702). Leave everything else unchanged, including `"dev": true`, license, engines and funding.
- Line 4700: `"version": "8.0.0",` → `"version": "8.1.0",`
- Line 4701: `"resolved": "https://registry.npmjs.org/css-what/-/css-what-8.0.0.tgz",` → `"resolved": "https://registry.npmjs.org/css-what/-/css-what-8.1.0.tgz",`
- Line 4702: `"integrity": "sha512-DH0Bqq3DNp5tdOReuNyAA+Ev4Y2GS5FMbZpeTLP6C4CDi0h5nL0BmUPChXw3o/qbHLDWHl49sbNqQVY7bMSDdw==",` → `"integrity": "sha512-P7VMq265N8+Qgb8o6dPpyGgq4oPa8kLaLKOadQva5Tk+JwPALXRh9TIqN3U4moxXJIUFrMFbgqg9D54FuWpGgQ==",`

Diff size: 3 changed lines, within `PATCH_MAX_LINES` (30).

### Acceptance criteria, with the check per edit
- **AC1:** `F1ServerApp/package-lock.json` resolves css-what to 8.1.0, with the registry's tarball URL and integrity, and is still valid JSON. Check: `python3 -c "import json;d=json.load(open('F1ServerApp/package-lock.json'));e=d['packages']['node_modules/css-what'];assert e['version']=='8.1.0' and e['resolved'].endswith('css-what-8.1.0.tgz') and e['integrity'].startswith('sha512-P7VMq265')"`.
- **AC2:** `git diff origin/main -- F1ServerApp/package.json` is empty, and the diff outside `specs/` is exactly the three lines above. Check: `git diff --stat origin/main -- . ':!specs'` plus `scope-check.py --tier patch`.
- **AC3:** the lockfile installs and builds. Run in `F1ServerApp`:
  - *Frontend restore* (`npm ci --force --ignore-scripts`) succeeds; npm verifies the new integrity against the downloaded tarball.
  - `npm ls css-what` shows only `css-what@8.1.0`, under both `beasties` and `css-select`.
  - *Frontend build* (`npm run build`, which runs beasties and therefore css-what) succeeds.

  Where the session's network or Node version does not allow this, the PR's frontend CI job is the check. It is the deciding check in any case (*Draft until green*).
- **AC4:** the advisory is closed. Check: `npm audit --package-lock-only` in `F1ServerApp` no longer reports GHSA-4x64-245j-54h4 for css-what. Dependabot alert 60 closes after the merge, which happens outside the session.

No production or test code changes, so there is no Tester launch and no coverage gate. *Gates of a patch*: the row for "a configuration file … (JSON)", with AC1–AC3 as the named check.

### Documentation updates
None.
- `docs/dependency-decisions.md` records only deliberate NuGet choices; this is a transitive npm patch-level bump.
- No area document or `ARCHITECTURE.md` statement names the css-what version.
- No decision record: below the threshold.

### PR notes
- Title: `[Frontend] Update css-what to 8.1.0`.
- Body: `Closes #798`.
- Release-notes label: `security`. It fixes a Dependabot advisory for a package that runs in the image's build stage.

RESULT: DONE
