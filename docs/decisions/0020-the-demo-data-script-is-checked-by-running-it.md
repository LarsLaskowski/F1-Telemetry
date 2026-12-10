# 0020: The demo data script is checked by running it

- **Status:** Proposed
- **Date:** 2026-12-10
- **Area:** Web app
- **Source:** Issue #690
- **Supersedes:** —

## Context

`F1ServerApp/demo/export-demo-data.mjs` is a Node script the maintainer runs by hand against a running server; it is
part of no build. The web app's Vitest run covers `src/**/*.spec.ts` only, the .NET coverage gate does not measure the
frontend, and the SonarQube analysis leaves out `F1ServerApp/**`. Issue #690 adds a `retime` command and a time check
to `verify` in it.

## Options considered

1. **Keep the logic in the script and check it by running it** — the committed recording it produces is unit-tested
   by a Vitest spec that reads the file; the commands are run on the committed data and on the old file.
2. **Move the time logic into a TypeScript module under `src/app/demo/` that the script imports** — unit-testable,
   but the script then depends on Node's type stripping (a warning or a failure on older Node versions) and tool code
   moves into the app's source tree.

## Decision

The script's new code has no unit test (option 1): its effect is tested through the committed recording, and the
commands are checked by running them. No coverage exclusion is needed, since no measure includes the file.

## Consequences

- A defect in `record` that no committed file shows is found only by the next recording; `verify`, which `record` runs
  at its end, catches a recording that does not follow the session time.
- Revisit when the script gets a test runner of its own.
