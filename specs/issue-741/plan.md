# Plan: Redact credentials in observability endpoints printed at start-up

Source: Issue #741
Tier: security — the change creates a redaction that keeps credentials (URL user info, query secrets) out of the console and container logs, which is handling of secrets and credentials.
Security areas touched: Outbound calls (the OTLP endpoints of `F1SERVER_OTLP_*`, only how they are printed), Logging of external data (the start-up console output)

## Problem / root cause

`Program.CheckObservability` (`F1Server/Program.cs:298-301`) concatenates the validated `Uri` values of
`ObservabilitySettings` into the start-up lines, which calls `Uri.ToString()`. `ToString()` returns the URL with its
user info, query and fragment, so `F1SERVER_OTLP_TRACES_URL=http://user:secret@otel:4317` prints
`http://user:secret@otel:4317/` to the console and from there into container logs. `ObservabilitySettings.ReadEndpoint`
(`F1Server.Observability/ObservabilitySettings.cs:121-140`) accepts such a URL because it only checks absoluteness and
the `http`/`https` scheme. This contradicts `docs/areas/observability.md` line 140: "Passwords and tokens are never
printed".

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The three endpoints are printed by string concatenation of `Uri?` | `F1Server/Program.cs:299-301` | confirmed |
| 2 | An endpoint with user info passes validation | `ObservabilitySettings.cs:132-136`: only `Uri.TryCreate(…, Absolute)` and scheme `http`/`https` | confirmed |
| 3 | Since #724 the settings hold `Uri` values (not raw strings) | `ObservabilitySettings.cs:63-73` | confirmed |
| 4 | `Uri.ToString()` keeps user info, query and fragment | .NET `Uri.ToString` documentation (unescaped canonical form of the whole URI) | confirmed |
| 5 | `GetComponents` with the flags `SchemeAndServer` and `Path` and `UriFormat.UriEscaped` returns scheme, host, a non-default port and the path, without user info, query and fragment; for `http://otel-collector:4317` it returns `http://otel-collector:4317/`, the same text `ToString()` prints today | to verify: by the AC1 and AC2 tests (Tester, steps 5/6); read so far in the .NET `UriComponents` documentation (`SchemeAndServer` = Scheme, Host, Port; `UserInfo`, `Query`, `Fragment` are separate flags) | unverified |
| 6 | An unset endpoint prints an empty value after the label today | `"…" + null` is `"…"`; `Program.cs:299-301` | confirmed |
| 7 | `Program` internals are visible to the test project, and tests run serially | `Program.cs:14` `InternalsVisibleTo("F1Server.Tests")`; `F1Server.Tests/TestInitializer.cs:7` `DoNotParallelize` | confirmed |
| 8 | No other place prints or logs the OTLP endpoints | `grep` for `TracesEndpoint`, `MetricsEndpoint`, `LoggingEndpoint` and `OpenTelemetry*Endpoint`: only exporter configuration in `ObservabilityConfiguration.cs` and `WebHosting.cs` | confirmed |
| 9 | Related defect (follow-up, *Out of scope*): `CheckTelemetry` prints `F1SERVER_TELEMETRY_HOST`, a URL string, unredacted | `Program.cs:351`; documented as a URL in `docs/areas/observability.md:110` | confirmed |

## Acceptance criteria

- AC1: For an endpoint with user info, a query or a fragment, the printed endpoint holds none of them: it is exactly
  scheme, host, port (when not the scheme's default) and path. Inputs (each as traces, metrics and logging endpoint
  across the cases): `http://user:secret@otel:4317` → `http://otel:4317/`; `http://token@otel:4317` →
  `http://otel:4317/`; `http://us%65r:s%40cret@otel:4317` → `http://otel:4317/`;
  `http://otel:4317/?api_key=secret#frag` → `http://otel:4317/`;
  `https://user:pw@otel.example:4318/v1/traces?x=secret` → `https://otel.example:4318/v1/traces`. The whole output
  contains neither `secret`, `pw`, `user` nor `token`.
- AC2: For an endpoint without user info, query or fragment the output is unchanged: with target `3`, traces
  `http://otel-collector:4317`, metrics and logging unset, the output is exactly the lines
  `Observability enabled:`, `   Target          : OpenTelemetry`, `   Traces endpoint : http://otel-collector:4317/`,
  `   Metrics endpoint: `, `   Logging endpoint: ` (an unset endpoint keeps its empty value).

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ProgramWriteObservabilitySettingsEndpointWithCredentialsPrintsRedactedEndpoint` (data rows per input of AC1, asserting the endpoint line and the absence of the secret parts) | `F1Server.Tests/ServerProgramObservabilityOutputTests.cs` |
| AC2 | `ProgramWriteObservabilitySettingsPlainEndpointPrintsUnchangedLines` | `F1Server.Tests/ServerProgramObservabilityOutputTests.cs` |

The tests build the settings with `ObservabilitySettings.Read` from a dictionary (as `ObservabilitySettingsTests`
does) and pass a `StringWriter`; no console redirection.

## Approach

- Move the five start-up lines of `CheckObservability` (the header `Observability enabled:` and the target and
  endpoint lines, `Program.cs:297-301`) into the new `Program.WriteObservabilitySettings(settings, output)`, which
  writes them to `output` with the same labels, order and spacing. `CheckObservability` calls it with `Console.Out`
  at the same place; everything else in `CheckObservability` stays.
- Each endpoint is written through a private static helper in `Program`, `FormatEndpoint(Uri? endpoint)`: `null` →
  empty string, otherwise `endpoint.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path,
  UriFormat.UriEscaped)`. One helper for the three lines; no copy per line.
- The exported endpoint is unchanged: `ObservabilityConfiguration` and `WebHosting` still receive the full `Uri`.
- Layout: unchanged from today (AC2 fixes it).
- The `S1192` suppression for `CheckObservability` in `GlobalSuppressions.cs` stays (its other literals remain); the
  new method's literals are each used once.

Early draft PR: no

## Options considered

- **Print `GetComponents(SchemeAndServer | Path)` (chosen)**: what the issue prescribes; the operator still sees
  where each signal goes, and the path stays visible for a misconfigured receiver path.
- **Print only scheme, host and port** (drop the path): would also hide a secret placed in the path, but the issue
  asks for the path, OTLP/gRPC endpoints normally have the path `/`, and a path is configuration, not a credential
  field. Lost; the residual is named under *Security considerations*.
- **Reject or warn about endpoints with user info in `ObservabilitySettings`**: changes which configurations start
  exporting (decision 0002 keeps a valid URL working) and is not asked for; the leak is in printing, not in accepting.
  Lost.
- **Replace the user info by a placeholder (`http://***@otel:4317/`)**: tells the operator credentials are set, but
  needs hand-built URL assembly instead of one library call and prints a different form than for other endpoints.
  Lost.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server` | `Program` (`F1Server/Program.cs`) | new `WriteObservabilitySettings`, private `FormatEndpoint`, `CheckObservability` calls it |
| `F1Server.Tests` | `ServerProgramObservabilityOutputTests` (new) | AC1, AC2 |

## Signatures (for the Dev's skeleton)

- `internal static void WriteObservabilitySettings(ObservabilitySettings settings, TextWriter output)` in
  `F1Server/Program.cs` (in the region of the other internal static `Program` methods, XML docs with both `<param>`).

## Test files

- `F1Server.Tests/ServerProgramObservabilityOutputTests.cs` (new, class `ServerProgramObservabilityOutputTests`,
  `Program` split by concern as `ServerProgramDatabaseConfigurationTests`).

Existing test code that calls a changed signature: none (`CheckObservability` is private and not called by tests).

Files of the change no unit test can cover: none (the one changed line in `CheckObservability` is the call; the
coverage gate is carried by the new method).

## Areas

- `docs/areas/observability.md` (1748 words, +25 words): the line "At startup the service prints the target and the
  three endpoints." (line 39) adds that each endpoint is printed as scheme, host, port and path only, never its user
  name, password, query or fragment.

## Documentation updates

- `docs/areas/observability.md` — as *Areas* (Dev). The sweep found no other statement on printed endpoints:
  `README.md`, `docs/ARCHITECTURE.md`, `SECURITY.md` and `docs/areas/deployment.md` say nothing about the start-up
  lines; line 140 ("Passwords and tokens are never printed") becomes true and stays. No changelog file exists; the
  release-notes label is the orchestrator's (PR).

## Architecture check

No guarantee in `docs/ARCHITECTURE.md` or `.squad/project.md` is weakened: the export path and decision 0002
(invalid settings skip the signal) are untouched; the change restores the documented rule that secrets are not
printed.

## Security considerations

- [x] No limits: no parsed input gains a bound.
- [x] Exceptions: none. `GetComponents` on an absolute `Uri` that `ObservabilitySettings` already validated throws
  nothing for these flags; a relative `Uri` cannot reach it (`ReadEndpoint` returns only absolute ones).
- Residual: a secret an operator places in the URL *path* is still printed (by design of the issue's form, see
  *Options considered*). The InfluxDB host line has the same leak (fact 9, follow-up).

## Decision records

- none: the fix restores a documented rule in the form the issue prescribes; the rejected forms are listed above and
  belong in the PR description.

## Out of scope / follow-ups

- Follow-up issue, title "Redact credentials in the InfluxDB host printed at start-up", body: "`Program.CheckTelemetry`
  prints `F1SERVER_TELEMETRY_HOST` as given (`F1Server/Program.cs:351`). The value is documented as a URL
  (`docs/areas/observability.md`), so `http://user:secret@influxdb:8086` prints its credentials to the console and
  container logs, contrary to 'Passwords and tokens are never printed'. The value is not parsed as a `Uri` today;
  print it redacted like the OTLP endpoints (#741) when it parses as an absolute URL, and only its host otherwise.
  Security area: Logging of external data." Labels: robustness, security.

## Challenge notes

Devil's Advocate, plan mode, specs/issue-741/plan.md

I checked the plan's claims against the code and they hold:
- **Print sites:** the endpoints are printed by string concatenation of `Uri?` values, at /home/user/F1-Telemetry/F1Server/Program.cs:299-301.
- **Validation:** `ReadEndpoint` (/home/user/F1-Telemetry/F1Server.Observability/ObservabilitySettings.cs:132-136) checks only that the URL is absolute and http or https. So a URL with user info passes. Its error line names only the variable, never the value, so that path does not leak.
- **No other leak of these values:** apart from the start-up lines, the endpoints only reach the exporter options (ObservabilityConfiguration.cs:66-68, 97, 140, 183; WebHosting.cs:98-132). No sibling path prints them.
- **Target value:** with target 3, `TracingTarget` prints as `OpenTelemetry` (TracingTarget.cs:21), so AC2's expected line is right.
- **Test access:** `InternalsVisibleTo` is at Program.cs:14.
- **The plan's own choices are reasonable:**
  - Moving the printing into a testable writer and using one formatting helper is the least invasive option.
  - Leaving the export path unchanged is right.
  - Making the InfluxDB host leak (Program.cs:351) a follow-up keeps the scope as the issue sets it.
  - The security tier is right.
- **Not run here:** dotnet is not installed in this environment, so I could not check the exact `GetComponents` output (fact 5). The plan already marks it unverified and makes the AC1 and AC2 tests the check, which is enough.

Objections:

1. minor: In the AC1 row `http://us%65r:s%40cret@otel:4317`, the check that the output does not contain `secret`, `user`, `pw` or `token` proves nothing. The input does not literally contain `secret` or `user`, so that check passes even when the user info is printed. Instruction for the Tester: in that row, assert that the output contains neither `us%65r` nor `s%40cret`, nor their decoded forms `user` and `s@cret`, in addition to the exact endpoint line `http://otel:4317/`.
