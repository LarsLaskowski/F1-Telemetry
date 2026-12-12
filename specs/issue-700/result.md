# Result: issue #700

Tier: patch/security. The fix is three exact edits (about 17 changed lines, within `PATCH_MAX_LINES` 30) with no
change to production logic, control flow, dependencies or permissions. Because one edit is in the server
`Dockerfile`, which is build configuration, the tier is `patch/security`.

Security areas touched: Docker/build configuration (`Dockerfile`). No dependency, no CI workflow and no security
area of `.squad/project.md` is touched.

Grouping: one issue, so there is no Triage grouping to confirm.

## Verified facts

- **`docker:S6570` (both findings): already closed.** Commit ec9a119 (#738) quoted both `"/p:Version=${VERSION}"`
  arguments in `Dockerfile` (lines 36 and 39 today). The SonarCloud API
  (`api/issues/search?componentKeys=networlddev_f1-telemetry&resolved=false&rules=docker:S6570,docker:S7020,typescript:S2699`)
  returns 2 open issues, neither of them S6570. The issue's "current lines" refer to e64a2da and are stale on this
  point. Status: verified.
- **`docker:S7020` at `Dockerfile:39`: open.** The publish `RUN` is one line of 128 characters. Status: verified
  (API and file).
- **`typescript:S2699` at `demo-api.interceptor.spec.ts:51`: open.** The test
  `keeps the base URL and drops a trailing slash` relies only on `httpTesting.expectOne(...)` throwing and has no
  `expect`. Status: verified (API and file).
- **ARG scope.** `ARG VERSION=0.0.0` sits at line 9, right after `FROM ${BASE_SDK} AS build`. The `publish` stage
  (`FROM build AS publish`) already uses `${VERSION}` without redeclaring it, so it relies on child stages inheriting
  the parent stage's build arguments today. Moving the ARG to a later line inside the same `build` stage leaves
  that scope as it is. Status: verified by reading.
- **Cache effect.** An `ARG` takes part in the cache key of every later `RUN`. Today, a new `VERSION` also
  invalidates the `dotnet restore` layer (line 30). After the move it no longer does. This affects build caching
  only, not what the image contains. Status: Docker's documented behavior, not measured; not a criterion.
- **Documentation.** `docs/ARCHITECTURE.md` (CI/CD section, "builds and publishes with `-p:Version=$VERSION`")
  stays correct in meaning. No area document mentions the Dockerfile's argument layout. The PR template asks for no
  changelog. No documentation update.

## Exact edits (orchestrator)

1. `Dockerfile`: delete lines 7–10, which are the two comment lines `# Release version derived from …` /
   `# local builds keep …`, the line `ARG VERSION=0.0.0` and the blank line after it. Line 5
   `FROM ${BASE_SDK} AS build` is then followed by a blank line and `WORKDIR /src`.
2. `Dockerfile`: insert the same three lines, unchanged and followed by one blank line, between
   `WORKDIR "/src"` + blank line and `RUN dotnet build …`. Leave the build line as it is (already quoted). The result:

   ```dockerfile
   WORKDIR "/src"

   # Release version derived from the vX.Y.Z git tag by the release workflow;
   # local builds keep the placeholder version from Directory.Build.props.
   ARG VERSION=0.0.0

   RUN dotnet build "./F1Server/F1Server.csproj" -c Release -o /app/build "/p:Version=${VERSION}"

   FROM build AS publish
   RUN dotnet publish "./F1Server/F1Server.csproj" -c Release -o /app \
       /p:UseAppHost=false "/p:Version=${VERSION}" --no-restore
   ```

   Do not add an `ARG VERSION` to the `publish` stage.
3. `F1ServerApp/src/app/demo/demo-api.interceptor.spec.ts`: in `keeps the base URL and drops a trailing slash`,
   replace the line `httpTesting.expectOne('https://demo/app/demo-data/api/livesessiondata.json').flush({});` with:

   ```ts
       const request = httpTesting.expectOne('https://demo/app/demo-data/api/livesessiondata.json');

       expect(request.request.method).toBe('GET');

       request.flush({});
   ```

   Keep the file's 4-space indentation inside `it`.

## Acceptance criteria and their checks

- **AC1:** the publish `RUN` in `Dockerfile` is split with a backslash continuation, and no physical line of it is
  longer than the line that holds the build command, which closes `docker:S7020`. Both `VERSION` uses stay quoted,
  so `docker:S6570` stays closed.
  Check: *Analyzer gate* `--lint-only` (hadolint) on `Dockerfile` is clean. After the PR is open, `sonar-check.py pr <n>`
  shows no S6570 or S7020 on `Dockerfile`.
- **AC2:** the injected version does not change. A build with `--build-arg VERSION=1.2.3` produces version 1.2.3,
  and a build without the argument produces 0.0.0. The build and publish stages behave as before.
  Check (orchestrator, Docker is present in the session; start `dockerd` first if needed, as *Criteria verified only
  in CI* says):
  `docker build --target publish --build-arg VERSION=1.2.3 -t f1-700:v123 .` followed by
  `docker run --rm --entrypoint sh f1-700:v123 -c 'grep -o "F1Server/1\.2\.3" /app/F1Server.deps.json'`
  must print one match. The same two commands without `--build-arg` (tag `f1-700:default`, pattern
  `F1Server/0\.0\.0`) must also print one match. Then a full `docker build -f Dockerfile .` must succeed (the
  *Image build check*). Remove the images afterwards. If no daemon can start, the *Image build check*
  reproduction from `.squad/stack.md` runs instead, AC2's version part stays with the CI release build (step 11),
  and the result is logged.
- **AC3:** the test `keeps the base URL and drops a trailing slash` has an explicit assertion
  (`expect(request.request.method).toBe('GET')`), which closes `typescript:S2699`, and it still passes.
  Check: *Frontend test* (`npm test -- --watch=false` in `F1ServerApp`) is green. After the PR is open,
  `sonar-check.py pr <n>` shows no S2699 on the spec file.

The edits contain no production code, so no new test is needed. Edit 3 is itself the test change.

## Options considered

One option. The issue prescribes the edits. Redeclaring `ARG VERSION` in `publish` is ruled out by the issue
and is not needed, because the stage inherits it.
