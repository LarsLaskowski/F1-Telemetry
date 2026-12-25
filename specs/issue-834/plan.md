# Plan: Redact OTLP endpoints whose password contains an unescaped slash

Source: Issue #834
Tier: security — it changes the guard that decides whether credentials in `F1SERVER_OTLP_*_URL` reach the console and container logs (handling of credentials; #808 was planned the same way).
Security areas touched: Logging of external data

## Problem / root cause

An unescaped `/`, `?` or `#` in a password ends the authority for .NET, so host and port of the parsed `Uri` are user
name and start of the password. `Program.FormatEndpoint` (`F1Server/Program.cs`) prints them, and for `/` the rest as
the path. Only `FormatTelemetryHost` (InfluxDB) asks `HasAtSignAfterAuthority` first; the three OTLP lines of
`WriteObservabilitySettings` do not.

Related defect in that check: it reads the parsed path, from which .NET has already removed dot segments.
`http://user:12/cret@otel:4317/..` has the path `/`, the `@` is gone, and `http://user:12/` is printed. Calling the
check as it stands would leave this hole in the OTLP lines; the InfluxDB line has it today.

## Verified facts

"Probe" is a scratch console program (.NET 11) running `Uri.TryCreate`, the current check and the planned one.

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `http://user:12/cret@otel:4317` has host `user`, path `/cret@otel:4317`, and is printed whole | probe | confirmed |
| 2 | With `?` or `#` instead of `/`, `http://user:12/` is printed: user name and start of the password | probe | confirmed |
| 3 | The current check misses an `@` followed by enough dot segments (`/..`, `/a/../..`, `/%2e%2e`) | probe | confirmed |
| 4 | The planned check, over 4 million random values in 25 forms (`http`, `https`, `ftp`, `file`, other schemes, `//`, `\\`, mixed slashes, leading blanks, no scheme): prints none that shows the placeholder today, and no `http` or `https` value with another host than the real one; everything it newly hides holds dot segments | probe comparing the complete host formatting before and after | confirmed |
| 5 | The InfluxDB line accepts every absolute URI with a host, also `//host/x`, `\\host\x` and `file://host\x`: their original text can lack a scheme, and `\` ends their authority. `http:\\user:secret@otel:4317` and `http:\/user:secret@otel:4317` have host `otel` | probe | confirmed |
| 6 | A refused value never reaches the lines; its error line names only the variable | `ReadEndpoint` in `F1Server.Observability/ObservabilitySettings.cs` | confirmed |
| 7 | Only `http` and `https` endpoints reach `FormatEndpoint` from the OTLP lines | `ReadEndpoint` | confirmed |
| 8 | `WriteObservabilitySettings` is the only place that prints the endpoints | search for the endpoint properties of `ObservabilitySettings` and `ObservabilityConfiguration` | confirmed |

## Acceptance criteria

- AC1: When an unescaped `@` follows the authority of an OTLP endpoint (after an unescaped `/`, `?` or `#`), its
  traces, metrics or logging line shows exactly `(not a valid URL)` after the label, and no part of the value appears
  in the output. Dot segments behind the `@` do not change this.
- AC2: Every other endpoint is printed as before, also one with an escaped `@` (`%40`) in its path, with backslashes
  after the scheme, a scheme in capitals or a leading blank; an unset one stays empty.
- AC3: The InfluxDB host line shows `(not a valid URL)` for such a value with dot segments behind the `@` too. Every
  other value is printed as before; in particular none that shows the placeholder today is printed, also not a value
  that starts with `//` or `\\` or uses `\` as separator.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ProgramWriteObservabilitySettingsAtSignAfterAuthorityPrintsPlaceholder` | `F1Server.Tests/ServerProgramObservabilityOutputTests.cs` |
| AC2 | `ProgramWriteObservabilitySettingsEndpointWithoutAtSignAfterAuthorityPrintsEndpoint`, `ProgramWriteObservabilitySettingsPlainEndpointPrintsUnchangedLines` | `F1Server.Tests/ServerProgramObservabilityOutputTests.cs` |
| AC3 | `ProgramWriteTelemetrySettingsUnreadableHostPrintsPlaceholder`, `ProgramWriteTelemetrySettingsBackslashBeforeAtSignPrintsPlaceholder` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |

- AC1 (new, the value set for all three signals, all five lines compared, no secret part in the output):
  `http://user:12/cret@otel:4317`, `http://user:12?cret@otel:4317`, `http://user:12#cret@otel:4317`,
  `https://us/er:12@otel:4317`, `http://otel:4317/?u=me@example.com`, and the two only the check on the original text
  catches: `http://user:12/cret@otel:4317/..`, `http://user:12/cret@otel:4317/a/%2e%2e/..`. Add `12`, `cret`, `me@` to
  `_secretParts`.
- AC2 (new): `http://otel:4317/a%40b` → `http://otel:4317/a%40b`; `http://otel:4317/a/../b` → `http://otel:4317/b`;
  and, all → `http://otel:4317/`: `http:\\user:secret@otel:4317`, `http:\/user:secret@otel:4317`,
  `HTTP://user:secret@otel:4317`, ` http://user:secret@otel:4317` (leading blank). These pass before the fix too; they
  guard against hiding too much. A lost backslash makes the value invalid, so `WriteSettings` fails on its error line.
  The existing tests keep their names, rows and assertions and must pass; the one that prints a redacted endpoint
  takes its five expected lines from the shared helper too (*Test files*).
- AC3, rows added to `…UnreadableHostPrintsPlaceholder`: `http://user:12/cret@influxdb:8086/..` (fails before the fix),
  `//user/cret@influxdb:8086`, `//user/cr:et@influxdb`.
- AC3, new `…BackslashBeforeAtSignPrintsPlaceholder`, verbatim strings: `\\user\cret@influxdb\..` (fails before the
  fix), `\\user\cret@influxdb`, `\\user\cret:x@influxdb`, `file://user\cret@influxdb`. With a lost backslash some would
  still print the placeholder, so the test takes the expected number of backslashes as a second argument (4, 3, 3
  and 1) and asserts it first.
- The rows that pass before the fix prove that the new check hides no less than today's. Each part of the check has a
  row only it handles: scheme by name (`\\user\cret:x@influxdb`, `//user/cr:et@influxdb`), its case (`HTTP://…`),
  leading blank, trimmed `\` (`http:\\…`), `\` as end (`\\user\cret@influxdb`).

## Approach

All in `F1Server/Program.cs`, private members only:

- `HasAtSignAfterAuthority` reads `uri.OriginalString` instead of the parsed components, as a `ReadOnlySpan<char>`:
  1. trim leading white space;
  2. remove the scheme only when the text starts with `uri.Scheme` and `:`, ignoring case — never up to "the first
     `:`", which can stand in the password when the value has no scheme;
  3. trim leading `/` and `\`;
  4. find the first `/`, `\`, `?` or `#`; the result is whether an `@` stands behind it (`false` when there is none).

  Its comment says why the original text is read: .NET removes dot segments, and an `@` with them, from the parsed path.
- `FormatEndpoint` returns `UnreadableHost` when the check is true, before it builds the URL.
- `FormatTelemetryHost` drops its own call in the first branch, which `FormatEndpoint` now covers (the placeholder
  holds no `%3F`, so the cut leaves it alone). The call in the branch without a scheme stays.
- XML comments of `UnreadableHost`, `FormatEndpoint` and `WriteObservabilitySettings` name the placeholder case.

Layout: label and order of the lines stay; only the value becomes the placeholder.

Accepted forms (fact 4 and 5):

| Form | Printed |
| ---- | ------- |
| scheme followed by any mix of two `/` and `\`, scheme in any case, leading blanks, `@` only in the authority | URL without user info |
| any form, `@` behind the first `/`, `\`, `?` or `#` after the authority's start | placeholder |
| `//host/x`, `\\host\x`, `file://host/x` without such an `@` (InfluxDB only) | `file://host/x`, as today |
| no scheme (InfluxDB only): checked with `http://` in front | host only, or the placeholder |

A legitimate URL with a raw `@` in path, query or fragment shows the placeholder: only the display is affected.

Early draft PR: no

## Options considered

- **Call the existing check from `FormatEndpoint` unchanged, as the issue suggests:** leaks for fact 3. Lost.
- **Fix only the OTLP lines and file the InfluxDB hole separately:** needs two checks for one rule. Lost.
- **Skip the scheme at the first `:`, or only when the text starts with no slash:** the first prints values hidden today
  (*Challenge* 1); the second works, but comparing with the parsed scheme states the condition directly. Lost.
- **Print the text behind the last `@` as host:** leaks when the `@` belongs to a query (`?u=me@secret`). Lost.
- **Refuse such an endpoint in `ObservabilitySettings`:** changes which signals are exported, against the issue's scope. Lost.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server` | `Program` in `F1Server/Program.cs` | three private methods, comments |
| `F1Server.Tests` | `ServerProgramObservabilityOutputTests`, `ServerProgramTelemetryOutputTests` | tests and rows above |

## Signatures (for the Dev's skeleton)

None: only bodies of private methods change, so there is no skeleton and the tests compile against the current code.

## Test files

`F1Server.Tests/ServerProgramObservabilityOutputTests.cs` and `F1Server.Tests/ServerProgramTelemetryOutputTests.cs`,
both existing; no test double. The five expected lines are built in one helper there, not copied per test.

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: none. `F1Server/Program.cs` is in `COVERAGE_EXCLUDES`, so the *Coverage
gate* does not measure it: the rows above are its proof, and every one is written.

## Areas

`docs/areas/observability.md (+40 words)`: *Activation*, what the endpoint lines show.

## Documentation updates

- `docs/areas/observability.md`, *Activation*, "At startup the service prints the target and the three endpoints, each
  without user name, password, query or fragment." (Dev): add that an endpoint with an unescaped `@` after the host part
  (in path, query or fragment) shows `(not a valid URL)` instead, even when the export with it works.
- Checked, no change: the host line under *InfluxDB export* and *Console output* of the same document (both become true
  without exception), `README.md`, `docs/ARCHITECTURE.md` (*Observability*); there is no changelog file.

## Architecture check

No guarantee of `docs/ARCHITECTURE.md` or `.squad/project.md` is touched; reading, validating and exporting stay.

## Security considerations

- [x] Limits: no limits; the operator sets the value.
- [x] Exceptions that reach the user: none new. The check needs no `:` in the original text and slices only
  behind a found position.
- The endpoint used for the export keeps the value as configured.

## Decision records

- none: no decision beyond the obvious fix

## Challenge

- Major 1, the check prints InfluxDB values that are hidden today (`\\user\cret@influxdb`): accepted. The earlier probe
  covered only values with a scheme. The check now handles `\` and removes the scheme by name (*Approach*); facts 4 and
  5, AC3, *Accepted forms* and the security notes are corrected. The three rows are added, in a test of their own that
  also asserts their backslashes.
- Minor 2, AC2 contradicts the exception for `http:\/user:secret@otel`: accepted. The exception is gone, the value is
  printed as `http://otel:4317/` and is an AC2 row.

## Security review

- `CHANGES_REQUIRED`, same defect, also with `//user/cret@influxdb:8086` and `//user/cr:et@influxdb`: resolved with the
  required variant, step by step as in *Approach*. All accepted forms were probed again on the complete host formatting
  (fact 4). Both requested rows are in AC3; fact 4, *Accepted forms* and the sentence about the `:` are corrected.

## Out of scope / follow-ups

- A credential typed without any raw `@` (`http://user:12/cret%40otel:4317`) looks like host and path and is printed as
  such; no rule can tell them apart.
- InfluxDB line only, unchanged: in a value without a scheme whose password starts with two slashes
  (`user://pw@influxdb`), .NET reads the user name as the scheme, and `user://influxdb/` is printed. The password is
  not; the value cannot be told apart from a URL with an unknown scheme.
