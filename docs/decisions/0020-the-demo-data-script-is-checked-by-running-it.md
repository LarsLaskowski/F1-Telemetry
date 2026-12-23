# 0020: The demo data script is checked by running it

- **Status:** Accepted
- **Date:** 2026-12-10
- **Area:** Web app
- **Source:** Issue #690, Issue #786
- **Supersedes:** —

## Context

`F1ServerApp/demo/export-demo-data.mjs` is a Node script the maintainer runs by hand against a running server; it is
part of no build. The web app's Vitest run covers `src/**/*.spec.ts` only, the .NET coverage gate does not measure the
frontend, and the SonarQube analysis leaves out `F1ServerApp/**`. Issue #690 adds a `retime` command and a time check
to `verify` in it. Issue #786 extends the address patterns of `verify`, whose accepted forms (Unicode e-mail addresses,
IPv6 notations) no committed file shows, because the committed data holds no address.

## Options considered

1. **Keep the logic in the script and check it by running it** — the committed recording it produces is unit-tested
   by a Vitest spec that reads the file; the commands are run on the committed data and on the old file.
2. **Move the time logic into a TypeScript module under `src/app/demo/` that the script imports** — unit-testable,
   but the script then depends on Node's type stripping (a warning or a failure on older Node versions) and tool code
   moves into the app's source tree.
3. **Move a self-contained check into a plain ES module beside the script** (`F1ServerApp/demo/`, with a type
   declaration) that a Vitest spec under `src/` imports — unit-testable in the existing CI job without type stripping
   and without tool code in the app; worth it only for logic that needs neither a server nor the file system.
4. **Start the script from a spec** — covers the whole command, but the spec needs the Node type definitions as a new
   dependency and a process per run.

## Decision

The script's commands have no unit test (option 1): their effect is tested through the committed recording, and they
are checked by running them. The address check, a pure function over a text, is a module of its own with a Vitest spec
(option 3). No coverage exclusion is needed, since no measure includes the files.

## Consequences

- A defect in `record` that no committed file shows is found only by the next recording; `verify`, which `record` runs
  at its end, catches a recording that does not follow the session time.
- Further logic of the script that is a pure function can move into a module the same way when it changes.
