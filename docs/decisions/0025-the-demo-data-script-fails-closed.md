# 0025: The demo data script fails instead of writing unchecked or incomplete data

- **Status:** Accepted
- **Date:** 2026-12-12
- **Area:** Web app
- **Source:** Issue #698, Issue #786
- **Supersedes:** —

## Context

`F1ServerApp/demo/export-demo-data.mjs` writes real server output into `F1ServerApp/src/demo-data`, which is committed
and published on GitHub Pages. Its anonymization replaces only the names passed with `--name`: without one, `record`
and `export` only warned and `verify` reported success after checking nothing. `export` deleted the previous export
before its first request and skipped every `404`, so an unreachable server or a renamed route left the folder empty or
incomplete. The script is run by hand and its commands have no unit test
([0020](0020-the-demo-data-script-is-checked-by-running-it.md)), so a mistake shows only in the committed data.

## Options considered

1. **Fail closed** — `verify` needs at least one name, `record` and `export` need one unless the operator opts out
   explicitly, `verify` also rejects e-mail, IPv4 and IPv6 addresses without any name, `export` writes into a staging
   folder and replaces the previous export only after every request succeeded, and a `404` is an error except on the
   endpoints where "not found" is an expected answer.
2. **Keep the warnings and rely on the operator** — no change to the workflow, but a forgotten or misspelled name
   still reaches the repository unnoticed.
3. **Request a track's newest shape only for tracks flagged `hasShape`** (#785) and treat its `404` as an error — but
   the per-game shape endpoint still answers `404` for a game without a learned outline, so the shape endpoints stay
   optional either way and the export would depend on a field of the track list for a check it does not need.

## Decision

The script fails closed (option 1): every check that can tell missing or unchecked data stops the run with a non-zero
exit code before anything replaces the previous export, and writing data without anonymization takes the explicit
`--no-anonymize` flag. The rules are in [Web app](../areas/web-app.md#demo-build).

## Consequences

- The documented workflow already passes `--name` to every command and keeps working; a recording or export of a
  server without real names needs `--no-anonymize`, and `retime`, which rewrites only the recording, needs no name.
- The address check is a pattern match: it catches no other kind of private value, and a string that looks like an
  address (a version number with four parts, eight or more colon-separated hexadecimal groups such as a certificate
  fingerprint) fails `verify` until the data changes. Of the IPv6 addresses only the spellings `::1` and `::` are
  allowed; a longer spelling of the same address is reported.
- A track shape endpoint that starts answering `404` for another reason is still skipped silently; the list of optional
  endpoints in the script is the place to revisit.
