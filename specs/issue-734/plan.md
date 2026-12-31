# Plan: Exit with code 1 when the telemetry ports cannot be opened

Source: Issue #734
Tier: standard — the process ends with another exit code and flushes its observability output first, a behavior change without any security control.
Security areas touched: none

## Problem / root cause

`StartApplication` in `F1Server/Program.cs` returns `true` when `TelemetryClient.StartReceiving()` fails, but its caller
`StartProgram` is `void` and uses the value only to skip the container's endless wait. `Main` never learns of the
failure and reaches its unconditional `return 0`. A related defect on the same path: `Main` does not call
`ShutdownObservability` as the database failure path does, so the error record of the failed start can be lost before
the OTLP batch export sends it.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `Main` returns 0 after `Error start receiving` in the container | `F1Server/Program.cs`: `StartProgram` is `void`, `Main` ends with `return 0` | confirmed |
| 2 | A database start-up failure returns 1 and flushes first | `F1Server/Program.cs`, `Main`: `WriteDatabaseStartupFailure`, `ShutdownObservability`, `return 1` | confirmed |
| 3 | `StartReceiving` returns `false` for a UDP or TCP port in use, and for any other exception of the start | `F1Server.Service/TelemetryClient.cs`: both sockets are opened in one `try`, `catch (Exception)` returns `false`; `TelemetryClientStartReceivingPortInUseReturnsFalse` covers UDP | confirmed |
| 4 | The failure is logged through the OTLP logger, which only `ShutdownObservability` disposes | `ErrorStartingReceiving` in `StartReceiving`; `LoggerFactory` is set in `ObservabilityConfiguration.ConfigureLogging` | confirmed |
| 5 | `Main` always uses UDP port 20777; no existing test binds it | default of `_port` in `TelemetryClient`; search of `F1Server.Tests` | confirmed |
| 6 | Tests do not run in parallel, so changing the environment and the console is safe | `[assembly: DoNotParallelize]` in `F1Server.Tests/TestInitializer.cs` | confirmed |
| 7 | Without the flush no OTLP connection is opened before `Main` returns, with it one is | to verify: the AC2 test fails before the fix and passes after it, Tester in step 5 and Dev in step 6 | unverified |
| 8 | `F1Server/Program.cs` carries no analyzer diagnostic, and the planned edit adds none once the `<returns>` tag is there | analyzer build of `F1Server` with the edit in a scratch copy: the missing tag (RH8105) was the only finding in the file | confirmed |

## Acceptance criteria

- AC1: In container mode, when the telemetry port is in use, `Program.Main` returns 1, and standard output still contains
  `Error start receiving` followed by the reason.
- AC2: In the same situation with OTLP logging configured, the pending log records are exported before `Main` returns.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ProgramMainTelemetryPortInUseReturnsOne` | `F1Server.Tests/ServerProgramTelemetryPortTests.cs` |
| AC2 | `ProgramMainTelemetryPortInUseExportsPendingLogs` | `F1Server.Tests/ServerProgramTelemetryPortTests.cs` |

Both tests hold UDP port 20777 with their own `UdpClient` for the whole call, since `Main` in container mode never
returns once the ports open. They set `DOTNET_RUNNING_IN_CONTAINER=true` and unset `F1SERVER_DB_HOST`,
`F1SERVER_DB_NAME`, `F1SERVER_WEB`, `F1SERVER_RUN_TELEMETRY_LOGGING` and every `F1SERVER_OTLP_*` and
`F1SERVER_TELEMETRY_*` variable they do not set. AC1 asserts the reason by `nameof(SocketException)`.

AC2 sets `F1SERVER_OTLP_TARGET=3` and `F1SERVER_OTLP_LOGGING_URL` to a `TcpListener` on a free loopback port and asserts
that a connection reached it when `Main` returned. Only the flush opens one that early: the batch export waits 5 seconds
by default. The listener closes each connection it accepts, so the export fails at once instead of waiting for its
timeout. If fact 7 is refuted, the Tester reports it instead of weakening the assertion.

## Approach

- `StartProgram` returns its `hasError` instead of nothing; its XML documentation gets a `<returns>`.
- `Main` keeps the result, unsubscribes its events and prints `Exit!` as before. On an error it then calls
  `ShutdownObservability(serviceProvider)` and returns 1; otherwise it returns 0.
- The result does not depend on the mode: outside the container the service still waits for a key press and then ends
  with 1 as well. No unit test reaches that path, because `Console.ReadKey` throws when input is redirected.
- `--test` and the usage text report no error and keep exit code 0.
- No console text is added or changed.
- The tests need `RunWithEnvironment` and its helper `SetEnvironmentVariables`, today private in
  `ServerProgramDatabaseConfigurationTests`. Both move unchanged to a shared test helper, so no further copy appears.

Early draft PR: no

## Options considered

one option: the failure is already computed and only has to be returned to `Main`, which owns the exit code.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server` | `F1Server/Program.cs` | `Main` and `StartProgram` as in *Approach* |
| `F1Server.Tests` | `ServerProgramTelemetryPortTests.cs` | new, AC1 and AC2 |
| `F1Server.Tests` | `Data/ProgramEnvironment.cs` | new, the two moved helper methods |
| `F1Server.Tests` | `ServerProgramDatabaseConfigurationTests.cs` | calls the moved helper |

## Signatures (for the Dev's skeleton)

None: no new API. The changed methods are private or keep their signature.

## Test files

- `F1Server.Tests/ServerProgramTelemetryPortTests.cs` (new, Tester)
- `F1Server.Tests/Data/ProgramEnvironment.cs` (new, Tester): internal static class with `RunWithEnvironment` (internal)
  and `SetEnvironmentVariables` (private)

Existing call sites: every `RunWithEnvironment` call in `ServerProgramDatabaseConfigurationTests.cs`, adapted by the
Tester. The assertions there stay unchanged.

Files no unit test can cover: none new. `F1Server/Program.cs` is already excluded from the coverage measure
(`COVERAGE_EXCLUDES`, `sonar.coverage.exclusions`); AC1 and AC2 test the change all the same.

## Areas

- `docs/areas/telemetry-ingestion.md` (+35 words): *Limits and errors*, the entry on ports that cannot be opened
- `docs/areas/deployment.md` (+5 words): *Service image*, the entry on container mode

## Documentation updates

All owned by the Dev:

- `docs/areas/telemetry-ingestion.md`: replace "in the container the process then exits" with the exit code 1, after the
  configured OpenTelemetry output is flushed; at once in the container, elsewhere after a key press.
- `docs/areas/deployment.md`: ports that cannot be opened end the process with exit code 1 and stop the container, as the
  two database cases do; a restart policy starts it again in all three.
- `README.md`: the sentence after the service configuration table that names exit code 1 for the database also names
  telemetry ports that cannot be opened, with a link to *Telemetry ingestion*.

`docs/areas/storage.md` describes only the database cases and stays true. `docs/ARCHITECTURE.md` names no exit code and
no port failure, so it needs no change. The repository keeps no changelog file.

## Architecture check

No guarantee of `.squad/project.md` or `docs/ARCHITECTURE.md` is touched. The observability flush reuses the existing
method.

## Security considerations

- [x] No limits: the change parses no input.
- [x] No new exception text: `Error start receiving` and the reason already go to the console only.

## Decision records

- none: no decision beyond the obvious fix; it follows the released record 0001 for a second start-up failure

## Out of scope / follow-ups

- none
