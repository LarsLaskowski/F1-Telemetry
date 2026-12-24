# Plan: Redact credentials in the InfluxDB host printed at start-up

Source: Issue #808
Tier: security — it adds the guard that decides whether credentials in `F1SERVER_TELEMETRY_HOST` reach the console and container logs (handling of credentials).
Security areas touched: Logging of external data

## Problem / root cause

`Program.CheckTelemetry` (`F1Server/Program.cs`) writes `F1SERVER_TELEMETRY_HOST` unchanged
(`Console.WriteLine($"   Host        : {telemetryHost}")`). User info and a query (`?token=…`) of the value end up in
the console and container logs. The OTLP endpoints already go through `Program.FormatEndpoint`; this line does not.

## Verified facts

"Probe" is a scratch console program (.NET 11, InfluxDB.Client 5.1.0) that ran `Uri.TryCreate` and
`new InfluxDBClient(value, "t")` on the values and forms this plan lists.

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The host is printed as given | `CheckTelemetry` in `F1Server/Program.cs` | confirmed |
| 2 | The value is documented as a URL | `README.md` configuration table, `docs/areas/observability.md` (*InfluxDB export*) | confirmed |
| 3 | The OTLP endpoints are printed without user info, query and fragment | `Program.FormatEndpoint`, `ServerProgramObservabilityOutputTests` | confirmed |
| 4 | "Parses as an absolute URL" alone is no safe test: `user:secret@influxdb:8086` is an absolute `Uri` with scheme `user` and an empty host, and `FormatEndpoint` returns it whole, secret included | probe | confirmed |
| 5 | `influxdb:8086` is an absolute `Uri` too (scheme `influxdb`, empty host) | probe | confirmed |
| 6 | An unescaped `/` or `?` in a password moves the rest into path or query: `http://user:12/cret@influxdb:8086` parses with host `user` and path `/cret@influxdb:8086` | probe | confirmed |
| 7 | A path keeps a raw `@` as `@` and an escaped one as `%40` in `UriFormat.UriEscaped` | probe | confirmed |
| 8 | A value the client refuses throws `UriFormatException` whose message does not contain the value | probe; `TelemetryWriter` constructor | confirmed |
| 9 | `CheckTelemetry` is the only place that prints the value; `InfluxDbHost` is otherwise read only by the `TelemetryWriter` constructor | search for `InfluxDbHost` and `F1SERVER_TELEMETRY_HOST` | confirmed |
| 10 | For `ftp`, `gopher`, `nntp`, `telnet` and `vsmacros` .NET knows no query: `?token=…` comes back from `FormatEndpoint` as `%3Ftoken=…`; cutting there leaves no query in any of 19 probed schemes | probe | confirmed |
| 11 | The OTLP lines are not affected by fact 10: only `http` and `https` endpoints are accepted | `ObservabilitySettings` in `F1Server.Observability` | confirmed |

## Acceptance criteria

- AC1: When the value is an absolute URL with a host, and no `@` follows its authority (AC3), the host line shows scheme, host, non-default port and path, as
  the OTLP lines do, the path only up to its first escaped question mark (`%3F`); no part of its user info, query or fragment appears in the output.
- AC2: When the value is not such a URL but a host, optionally with user info, port, path or query, the host line shows
  only the host name or address.
- AC3: When no host can be told apart from a possible credential, the host line shows exactly
  `(not a valid URL)` and nothing of the value. That includes every value with an unescaped `@` after the authority
  (in path, query or fragment), also one the connection works with.
- AC4: The bucket, organization and token lines are unchanged, and the configuration used for the connection keeps the
  value as given, credentials included.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ProgramWriteTelemetrySettingsAbsoluteUrlPrintsRedactedUrl` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |
| AC2 | `ProgramWriteTelemetrySettingsHostWithoutSchemePrintsOnlyHost` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |
| AC3 | `ProgramWriteTelemetrySettingsUnreadableHostPrintsPlaceholder` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |
| AC1, AC4 | `ProgramCheckTelemetryHostWithCredentialsPrintsRedactedHostAndKeepsConfiguration` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |
| AC4 | `ProgramWriteTelemetrySettingsWritesAllLines` | `F1Server.Tests/ServerProgramTelemetryOutputTests.cs` |

Rows (value → printed host). Each test also asserts that no secret part of its value appears in the whole output.

- AC1: `http://user:secret@influxdb:8086` → `http://influxdb:8086/`; `http://influxdb:8086` → `http://influxdb:8086/`;
  `https://influxdb.example/base?token=secret#frag` → `https://influxdb.example/base`;
  `ftp://user:secret@influxdb/x` → `ftp://influxdb/x`; `ftp://influxdb/x?token=secret` → `ftp://influxdb/x` (fact 10);
  `http://influxdb/x%3ftoken=secret` → `http://influxdb/x` (the cut ignores case).
- AC2: `influxdb` and `influxdb:8086` → `influxdb`; `192.168.1.5:8086` → `192.168.1.5`; `[::1]:8086` → `[::1]`;
  `user:secret@influxdb:8086`, `token@influxdb:8086` and `influxdb:8086/?token=secret` → `influxdb`.
- AC3, each guard with an input only it rejects:
  - `@` after the authority of a URL: `http://user:12/cret@influxdb:8086`, `http://user:12?cret@influxdb:8086`,
    `http://user:12#cret@influxdb:8086` (only the fragment component holds its `@`),
    `http://influxdb:8086/?org=me@example.com`
  - `@` after the authority without a scheme: `user:12/cret@influxdb:8086`
  - `://` in a value that is no URL: `http://influxdb:port` (without the guard it prints `http`)
  - not parseable at all: `user:se/cret@influxdb:8086`, `secret value`
- `ProgramCheckTelemetry…` proves the start-up path itself: it sets the four `F1SERVER_TELEMETRY_*` variables (host
  `http://user:secret@influxdb:8086`), captures `Console.Out`, calls `CheckTelemetry` with a provider holding a real
  `TelemetryConfiguration`, and restores variables and console in `finally`, as
  `ServerProgramDatabaseConfigurationTests.RunWithEnvironment` does. It asserts the line
  `   Host        : http://influxdb:8086/`, no secret part in the output, and `InfluxDbHost` equal to the value as given. It fails on
  the current code.

## Approach

- `CheckTelemetry` keeps reading, storing and the "Configuring live telemetry..." line. Its four detail lines move to
  the new `WriteTelemetrySettings`, called with `telemetryConfig` and `Console.Out`, the pattern of
  `WriteObservabilitySettings`. Layout, labels and order stay byte for byte, the odd `   Token:      : available`
  included; only the host value changes.
- A new private static method `FormatTelemetryHost`, taking the configured string and returning the printed one,
  never returns the raw value:
  1. The value parses as an absolute `Uri` **and** its `Host` is not empty (facts 4 and 5): return
     `FormatEndpoint(uri)` cut before its first `%3F`, compared without regard to case (fact 10), or the placeholder when
     an `@` follows the authority (fact 6).
  2. Otherwise, when the value does not contain `Uri.SchemeDelimiter` and parses as an absolute `Uri` with
     `Uri.UriSchemeHttp` and `Uri.SchemeDelimiter` put in front: return `uri.Host`, or the placeholder when an `@`
     follows the authority.
  3. Otherwise return the placeholder, a private constant `(not a valid URL)`.
- "An `@` follows the authority" is one shared private check: the components
  `UriComponents.PathAndQuery | UriComponents.Fragment` in `UriFormat.UriEscaped` contain `@`. A legitimate path with a
  raw `@` therefore shows the placeholder: accepted, only the display is affected.
- `FormatEndpoint` and the OTLP lines stay unchanged.

Accepted forms, from the probe:

| Form | Printed |
| ---- | ------- |
| absolute with host (`http`, `https`, `ftp`, `http:\\…`, surrounding blanks) | redacted URL |
| `name:port`, `user:pw@host[:port]` (a scheme without host), bare host, IPv4, IPv6 in brackets | host only |
| `//user:pw@host`, `\\user:pw@host\x`, `/path`, `file:///x`, `user:pw@`, blanks only | placeholder |
| `http://a@b@host`, `http:/user:pw@host`, `http//user:pw@host`, a password with raw `/`, `?` or `#` | placeholder |
| `http:user:pw@host` | host only |
| `?` in a URL whose scheme has no query (`ftp`, `gopher`, `nntp`, `telnet`, `vsmacros`), or a typed `%3F` | redacted URL, cut there |

A credential without any delimiter (the variable set to only a token) looks like a host name and is printed as one; no
rule can tell them apart.

Early draft PR: no

## Options considered

- **`FormatEndpoint` for every value that parses as absolute, as the issue words it:** prints
  `user:secret@influxdb:8086` whole (fact 4). Lost.
- **Only `http`/`https` URLs, the placeholder for everything else:** the shortest safe rule, but the issue asks for the
  host of other values, which helps an operator see a missing scheme. Lost.
- **Cut the string at the last `@`:** leaks for `influxdb:8086/?token=a@secret`. Lost.
- **Put the `@` check into `FormatEndpoint`:** also changes the OTLP lines, which this issue does not ask for; see
  *Out of scope / follow-ups*. Lost.
- **The placeholder instead of the cut at `%3F`:** as safe, but hides the host, which can be told apart here. Lost.
- **Refuse a host with credentials at start-up:** changes which configurations work. Lost.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server` | `Program` in `F1Server/Program.cs` | new `WriteTelemetrySettings`, private helpers and constant; `CheckTelemetry` becomes internal and calls it |
| `F1Server.Tests` | `ServerProgramTelemetryOutputTests` | new |

## Signatures (for the Dev's skeleton)

- `internal static void WriteTelemetrySettings(TelemetryConfiguration configuration, TextWriter output)` in `Program`,
  beside `WriteObservabilitySettings`

- `internal static void CheckTelemetry(IServiceProvider serviceProvider)` in `Program`: private today, only the
  visibility changes; it moves up to the other internal methods

The skeleton rewrites only `F1Server/Program.cs`: the body of `WriteTelemetrySettings` stays empty and the body of
`CheckTelemetry` untouched until step 6.

## Test files

`F1Server.Tests/ServerProgramTelemetryOutputTests.cs` (new), with a real `TelemetryConfiguration` filled through
`SetConfigurationData` and a `StringWriter`; no test double.

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: none. `F1Server/Program.cs` is already in `COVERAGE_EXCLUDES`
(`.squad/tools/squad_settings.py`, start-up wiring), so the *Coverage gate* does not measure the new code: the rows
above are its only proof, and every one of them is written. The Reviewer confirms that no other line prints the value.

## Areas

`docs/areas/observability.md (+65 words)`: *InfluxDB export*, what the start-up line shows of the host.

## Documentation updates

- `docs/areas/observability.md`, *InfluxDB export*, the sentence "At startup the service prints the host, bucket and
  organization; the token is only reported as available, never printed." (Dev): add that the host is printed without
  user name, password, query and fragment, that a value without a scheme shows only its host, and that a value neither
  can be read from shows `(not a valid URL)`, as does one with an unescaped `@` after the host, even when the
  connection works.
- Checked, no change: *Console output* of the same document ("Passwords and tokens are never printed") becomes true for
  this line; the `README.md` table and `docs/ARCHITECTURE.md` (*Observability*) do not describe the printed value.

## Architecture check

No guarantee of `docs/ARCHITECTURE.md` or `.squad/project.md` is touched; reading the variables, the connection and the
start-up order stay.

## Security considerations

- [x] Limits: no limits; the operator sets the value.
- [x] Exceptions that reach the user: none new. `Uri.TryCreate` does not throw on a malformed value.
- The raw value is never a fallback: every path returns components of a parsed `Uri` or the constant.
- User info in the URL still reaches the InfluxDB client unchanged (AC4).

## Decision records

- none: no decision beyond the obvious fix

## Challenge

- Major 1, no test fails while `CheckTelemetry` prints the raw value: accepted. `CheckTelemetry` becomes internal and
  gets its own test over the environment variables, which also proves the second half of AC4.
- Minor 2, AC1 contradicts the `@` rule: accepted, the rule stays. AC1 excludes the case, AC3 names it with a row, and
  the documentation update says that such a value can still connect.
- Minor 3, no fragment row for the `@` guard: accepted, row added to AC3.

## Security review

- `APPROVED`; its one note, the missing fragment row, is resolved by the same AC3 row.

## Out of scope / follow-ups

- Proposed issue "Redact OTLP endpoints whose password contains an unescaped slash": `FormatEndpoint` prints
  `http://user:12/cret@otel:4317` whole (fact 6 applies to it too).
- Proposed issue "An InfluxDB host that is no URL ends the service with an unhandled exception": the `TelemetryWriter`
  constructor lets the `UriFormatException` of `new InfluxDBClient` through (value `influxdb`), and `Program.Main` does
  not catch it.

## Amendments

| Criterion | Change | Reason | Step | Decided by |
| --------- | ------ | ------ | ---- | ---------- |
| AC1 | the path is shown only up to its first `%3F`; two rows added | schemes without a query in .NET printed the query as part of the path (fact 10) | 6 | Lead |
