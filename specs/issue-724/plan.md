# Plan: Observability configuration crashes on invalid URLs and may export twice

Source: Issue #724
Tier: standard — behavior changes in start-up configuration, export ownership and the InfluxDB readiness check; no
security control is created or changed (the URL check keeps malformed operator input from crashing the start: input
handling).
Security areas touched: Outbound calls (OTLP exporters, `F1SERVER_OTLP_*`; InfluxDB readiness requests of
`TelemetryWriter`)

## Problem / root cause

1. `new Uri(string)` runs inside the OTLP exporter callbacks (`ObservabilityConfiguration.cs:100`, `:143`, `:186`;
   `WebHosting.cs:113`, `:146`, `:176`) with the raw variable value; nothing validates it, so a malformed value throws
   out of `Program.CheckObservability` (`Program.cs:234-287`) and ends the process.
2. `WebHosting.SetObservability` registers a tracer provider with the sources `F1-Telemetry-WebAPI`/`F1-Telemetry`
   (`WebHosting.cs:90-91`) and a meter provider with `F1-Telemetry.Metrics` (`:170`), which the service-level
   providers (`ObservabilityConfiguration.cs:91-92`, `:133`) already subscribe to.
3. `Program.cs:249` accepts any integer and casts it to `TracingTarget`; the service tracer sends everything but `3`
   to the console (`ObservabilityConfiguration.cs:96-107`), the web tracer exports only `1` and `3`
   (`WebHosting.cs:109-121`).
4. `WebHosting.cs:267` takes `applicationData.Logger ?? …`, but `F1ServerApplicationData.Logger` is non-nullable with
   default `NullLogger.Instance` (`F1ServerApplicationData.cs:53`): the web host start failure and the fastest-lap
   cache failure (`WebHosting.cs:308`, `:312`) are dropped without OTLP logging.
5. `TelemetryWriter.InitializeReadinessAsync` (`TelemetryWriter.cs:111-133`) runs once; `IsReady` stays false and
   every `Write*` drops its point.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Invalid URL is unhandled at start-up for all three signals | root cause 1; no `try` around `CheckObservability` in `Main` (`Program.cs:59`); exit code 134 not re-run (the fix removes every `new Uri(string)`) | confirmed |
| 2 | Two tracer and two meter providers subscribe to the same sources and meter | root cause 2 | confirmed |
| 3 | Each provider has its own listener and exporter, so service data is exported twice | to verify: AC4 tests that the web providers receive no service span or measurement (Tester, step 5); claim from the OpenTelemetry SDK design, the duplicate itself is not measured and the fix removes the overlap either way | unverified |
| 4 | `F1SERVER_OTLP_TARGET` accepts any integer, behaving differently per signal | root cause 3 | confirmed |
| 5 | Issue example: "Error initializing database connection!" is invisible | logger-only (`TelemetryClient.cs:346`), but the failure reaches stderr through `Program.cs:69-71`, `:191-195` (#735, record 0001); the issue's line `:208` is stale; refuted on `main` | refuted |
| 6 | Other start-up failures: `StartReceiving` is printed (`Program.cs:418-419`); web host start and cache failures are dropped | root cause 4 (related defect: dead `??` fallback) | confirmed |
| 7 | `WebApplication.CreateBuilder()` registers the console logging provider | to verify: AC5 test (default host builder of ASP.NET Core), Tester, step 5 | unverified |
| 8 | Readiness is checked once | root cause 5; `ReadyAsync()` "return null if the InfluxDB is not ready" (`InfluxDB.Client.xml` 5.1.0), today a caught `NullReferenceException` (`TelemetryWriter.cs:123`); `ReadyAsync` takes no token | confirmed |
| 9 | `ReadyAsync` "is not supported by InfluxDB Cloud" | same XML doc; effect against Cloud not measured; follow-up issue | confirmed |
| 10 | Health keeps working: `CheckTracing` tests `new ActivitySource("F1-Telemetry").HasListeners()` (`ServerHealthController.cs:194`); the service tracer keeps that source | read | confirmed |
| 11 | Related defect: `ServerHealthController.cs:194` creates an `ActivitySource` per request and never disposes it | read; follow-up issue | confirmed |
| 12 | `Task.Delay(TimeSpan, TimeProvider, CancellationToken)` exists | `System.Runtime.xml` (net11.0 ref) | confirmed |
| 13 | Test seams: `BaseProcessor<Activity>`, `AddProcessor`, `BaseExportingMetricReader(BaseExporter<Metric>)`, `AddReader` | `OpenTelemetry.xml` 1.21.0 | confirmed |
| 14 | `AddAspNetCoreInstrumentation`/`AddHttpClientInstrumentation` run on an `Sdk.Create…ProviderBuilder()` outside a host | to verify: AC4 tests, Tester, step 5 | unverified |
| 15 | `Program.cs`, `WebHosting.cs`, `ObservabilityConfiguration.cs` are excluded from coverage | `squad_settings.py:62`, `ci.yml:154` | confirmed |
| 16 | F1 spans inside a request keep a recorded parent once the web tracer drops the F1 sources | web tracer samples request spans `AlwaysOn` (`WebHosting.cs:92`); service tracer has the SDK default parent-based sampler | confirmed |

## Acceptance criteria

- AC1: `ObservabilitySettings.Read` returns, without throwing, a null endpoint for a signal whose variable
  (`F1SERVER_OTLP_TRACES_URL`, `F1SERVER_OTLP_METRICS_URL`, `F1SERVER_OTLP_LOGGING_URL`, or the fallback
  `F1SERVER_OTLP_URL`) holds a value that is not an absolute `http`/`https` URL — at least `otel-collector:4317`,
  `localhost`, `/otel`, `ftp://host:4317`, `http://`, `not a url` — and writes exactly the line
  `Observability: <variable> is not an absolute http or https URL, <traces|metrics|logs> are not exported` to the
  error output; the other signals' endpoints are unchanged.
- AC2: `http://otel-collector:4317`, `https://collector.example:4317` and `HTTP://otel:4317` are returned as
  `new Uri(value)` without a line. Unset, empty or whitespace-only is "not set": null, no line; a not-set
  `F1SERVER_OTLP_TRACES_URL` falls back to `F1SERVER_OTLP_URL`, an invalid one does not.
- AC3: `F1SERVER_OTLP_TARGET` `1` gives `Console`, `3` gives `OpenTelemetry`; any other set value (`0`, `2`, `4`,
  `-1`, `abc`, `3.0`) gives `NotSet` and exactly the line
  `Observability: F1SERVER_OTLP_TARGET must be 1 (console) or 3 (OpenTelemetry), OpenTelemetry stays off`; unset or
  blank gives `NotSet` without a line. `IsEnabled` is true exactly when the target is `1` or `3` and one endpoint is
  not null.
- AC4: A provider configured by `WebHosting.ConfigureWebTracing` records no span of `F1-Telemetry` or
  `F1-Telemetry-WebAPI`, one configured by `WebHosting.ConfigureWebMetrics` exports no metric of
  `F1-Telemetry.Metrics`; a control source and meter the test adds are recorded.
- AC5: `WebHosting.CreateStartupLogger` on the services of `WebApplication.CreateBuilder().Build()` returns a logger
  enabled for `Error` whose factory holds the console provider. Path: `ObserveStartupTask` logs through `_logger`,
  which `StartWebHosting` sets from `CreateStartupLogger`.
- AC6: `TelemetryWriter.WaitForReadinessAsync` repeats the check after `ReadinessRetryInterval` (10 s, requested from
  the injected `TimeProvider`) while it returns false or throws, sets `IsReady` at the first true and checks no more;
  cancellation ends it without `IsReady` and without an exception.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `ObservabilitySettingsReadInvalidEndpointSkipsSignalAndReports` (DataRow per variable and value) | `F1Server.Tests/Observability/ObservabilitySettingsTests.cs` |
| AC2 | `ObservabilitySettingsReadValidEndpointReturnsUri`, `ObservabilitySettingsReadBlankEndpointReturnsNullWithoutReport`, `ObservabilitySettingsReadBlankTracesUrlUsesLegacyUrl`, `ObservabilitySettingsReadInvalidTracesUrlIgnoresLegacyUrl` | same |
| AC3 | `ObservabilitySettingsReadKnownTargetReturnsTarget`, `ObservabilitySettingsReadUnknownTargetDisablesAndReports`, `ObservabilitySettingsReadMissingTargetDisablesWithoutReport`, `ObservabilitySettingsIsEnabledWithoutEndpointReturnsFalse` | same |
| AC4 | `WebHostingConfigureWebTracingServiceSourcesNotRecorded`, `WebHostingConfigureWebMetricsServiceMeterNotExported` | `F1Server.Tests/WebApi/WebHostingTests.cs` |
| AC5 | `WebHostingCreateStartupLoggerWebApplicationLogsToConsole` | same |
| AC6 | `TelemetryWriterWaitForReadinessNotReadyRetriesAfterInterval`, `TelemetryWriterWaitForReadinessCheckThrowsRetries`, `TelemetryWriterWaitForReadinessReadyStopsChecking`, `TelemetryWriterWaitForReadinessCancelledStopsWithoutReady` | `F1Server.Tests/TelemetryWriterTests.cs` |

## Approach

Console output: the exact lines of AC1 and AC3, one per finding, on the standard error output, before Program's
existing "Observability enabled:" / "Observability not available!" output; the value is never printed.

1. **`ObservabilitySettings`** (new, covered, `F1Server.Observability`): `Read` reads the five variables through the
   given delegate. Endpoint: blank is not set; otherwise valid exactly when `Uri.TryCreate(value, UriKind.Absolute,
   out uri)` succeeds and `uri.Scheme` is `http` or `https` (the scheme check also rejects what `Uri` parses as a
   custom scheme, `otel-collector:4317`, or as a Unix file path, `/otel`). Target: blank is `NotSet`; otherwise
   `int.TryParse` with `NumberStyles.Integer` and the invariant culture, valid only for 1 and 3 (so `" 3 "`, `+3`,
   `03` are accepted as 3). Private constructor storing the four values. Program's `CheckObservability` calls
   `Read(Environment.GetEnvironmentVariable, Console.Error)`, branches on `IsEnabled`, prints the report as today and
   calls `ConfigureObservability(settings)`.
2. **`ObservabilityConfiguration`**: endpoint properties become `Uri?`, assigned to `Endpoint` directly; no
   `new Uri`.
3. **`WebHosting`**: the bodies of `WithTracing`/`WithMetrics` move into `ConfigureWebTracing`/`ConfigureWebMetrics`
   without `AddSource("F1-Telemetry…")` and `AddMeter(MetricsName.F1MeterName)`; tracing exports to the console for
   target `Console`, over OTLP for `OpenTelemetry`. Logging uses the `Uri` property. `_logger` comes from
   `CreateStartupLogger(_webApplication.Services)`; with OTLP logging the web host's factory also exports over OTLP
   (`ActivateLogging`), so nothing is lost.
4. **`TelemetryWriter`**: `[assembly: InternalsVisibleTo("F1Server.Tests")]`; the constructor resolves
   `GetService<TimeProvider>() ?? TimeProvider.System` and starts `WaitForReadinessAsync(CheckInfluxReadinessAsync,
   token)` instead of `InitializeReadinessAsync` (removed). Private `CheckInfluxReadinessAsync` returns true only for
   a non-null `Ready` with status `Ready`. The loop catches the check's exceptions (activity error as today) but not
   the `OperationCanceledException` of `Task.Delay(ReadinessRetryInterval, _timeProvider, token)`, which ends it.
   Resource bound: one readiness request at a time, at most one per 10 s, only until ready; the test observes it
   through the injected `TimeProvider` (requested delays) and the check delegate (call count).

Early draft PR: no

## Options considered

- Invalid settings — skip and report (chosen), end the service, fall back to console: record 0002.
- Double export — web providers carry only HTTP instrumentation (chosen), one provider set in
  `F1Server.Observability`, hand the sources to the web host: record 0003.
- Start-up errors (point 4) — the web host's own logger, which has the console provider (chosen); a console logger for
  every component while OTLP logging is off lost: it ends the opt-in of logs, floods the console with per-packet
  warnings and writes packet values there (security area *Logging of external data*).
- InfluxDB — retry until ready (chosen); a check per write batch lost: points are dropped before a batch exists and it
  adds a request per batch; dropping the check lost: `GET api/serverhealth` relies on it ([Web API](../../docs/areas/web-api.md)).
- Split the issue: rejected, points 1–4 share the start-up path and its documents; point 5 is small.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Observability` | `ObservabilitySettings.cs` (new), `ObservabilityConfiguration.cs` | Approach 1, 2 |
| `F1Server` | `Program.cs` | `CheckObservability` uses `ObservabilitySettings` |
| `F1Server.WebApi` | `WebHosting.cs` | Approach 3 |
| `F1Server.Telemetry` | `TelemetryWriter.cs` | Approach 4 |

## Signatures (for the Dev's skeleton)

`F1Server.Observability.ObservabilitySettings` (`public sealed class`):

- `public static ObservabilitySettings Read(Func<string, string?> readVariable, TextWriter errorOutput)`
- `public Uri? TracesEndpoint { get; }`, `public Uri? MetricsEndpoint { get; }`, `public Uri? LoggingEndpoint { get; }`
- `public TracingTarget Target { get; }`
- `public bool IsEnabled { get; }`

`ObservabilityConfiguration`:

- `public void ConfigureObservability(ObservabilitySettings settings)`
- `public Uri? OpenTelemetryTracesEndpoint { get; set; }`, `public Uri? OpenTelemetryMetricsEndpoint { get; set; }`,
  `public Uri? OpenTelemetryLoggingEndpoint { get; set; }`
- Deleted: `ConfigureObservability(string?, string?, string?, TracingTarget)`.

`WebHosting`:

- `internal static void ConfigureWebTracing(TracerProviderBuilder tracing, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)`
- `internal static void ConfigureWebMetrics(MeterProviderBuilder metrics, ObservabilityConfiguration observabilityConfiguration, ResourceBuilder resourceBuilder)`
- `internal static ILogger CreateStartupLogger(IServiceProvider webApplicationServices)`

`TelemetryWriter`:

- `internal static readonly TimeSpan ReadinessRetryInterval`
- `internal Task WaitForReadinessAsync(Func<Task<bool>> readinessCheck, CancellationToken cancellationToken)`

The skeleton adapts `Program.CheckObservability` and the `WebHosting`/`ObservabilityConfiguration` call sites to the
new types so *Build* passes. Names checked against *Writing code*: no nested type, at most three parameters, no
keyword names.

## Test files

`F1Server.Tests/Observability/ObservabilitySettingsTests.cs`, `F1Server.Tests/WebApi/WebHostingTests.cs` (new),
`F1Server.Tests/TelemetryWriterTests.cs`. New doubles (Tester): `RecordingActivityProcessor` and
`RecordingMetricExporter` in `F1Server.Tests/Observability/`; `ImmediateTimeProvider` (records each requested delay,
fires the timer without waiting) with its `ImmediateTimer` in `F1Server.Tests/Data/`. Tracing tests use target
`Console`, so no OTLP connection is attempted.

Existing test call sites: none call a changed signature. `TelemetryWriterIsConfiguredWithCompleteConfigurationReturnsTrue`
stays unchanged: its writer now starts the retry loop against `127.0.0.1:1`, which its `using` cancels; it asserts only
`IsConfigured`.

Files no unit test can cover: none new; `Program.cs`, `WebHosting.cs`, `ObservabilityConfiguration.cs` stay excluded,
their new logic is in `ObservabilitySettings.cs` or reached through the internal methods above.

## Areas

- `docs/areas/observability.md (+170 words)`: *Activation* — target `1`/`3` only, other values reported (AC3 text)
  and OpenTelemetry off; an endpoint must be an absolute `http`/`https` URL, otherwise reported (AC1 text) and that
  signal off, blank counts as not set; *Traces*/*Metrics* — the HTTP instrumentation adds to the export, nothing is
  exported twice; *InfluxDB export* — readiness repeated every 10 seconds until InfluxDB answers ready, then not
  again (replaces "checked once"); *Console output* — web host start-up failures appear on the console with or without
  OTLP logging; *Related decisions* — 0002, 0003.
- `docs/areas/web-api.md (+15 words)`: *Health endpoints* — InfluxDB counts as ready once it answered ready; the check
  repeats every 10 seconds until then.

## Documentation updates

Dev, after the code is green:

- `README.md` — *OpenTelemetry integration*: "numeric value" becomes `1` or `3`; the table says other target values
  and invalid endpoint URLs are reported and leave OpenTelemetry or the signal off, endpoints are absolute
  `http`/`https` URLs; the InfluxDB row notes the readiness retry.
- `docs/ARCHITECTURE.md` *Observability* — the web host adds providers for its HTTP instrumentation only, the service's
  sources and meter are exported by `F1Server.Observability`; links 0003 (and 0002 beside "per-signal").
- `.squad/project.md (+20 words)` (Dev reports the text, orchestrator writes it): *Security areas*, Outbound calls —
  endpoints validated in `F1Server.Observability/ObservabilitySettings.cs`, exporters also in
  `F1Server.WebApi/WebHosting.cs`, InfluxDB readiness in `F1Server.Telemetry/TelemetryWriter.cs`; *Integration
  surface* — observability read in `ObservabilitySettings.cs`, pinned by `ObservabilitySettingsTests.cs`.
- `docs/UNIT_TESTS.md (Test doubles +60 words)` (Tester): the three doubles above, one line each.

No changelog: release notes come from PR labels (`CONTRIBUTING.md`).

## Architecture check

Per-signal opt-in activation and "the service works without a collector" are kept and strengthened (a bad setting no
longer stops it). No guarantee of `.squad/project.md` is touched; record 0001 (storage) is unaffected.

## Security considerations

- [x] No limits: no parsed input has a byte or length limit.
- [x] Exceptions reaching user-visible output: none. Invalid settings produce the fixed AC1/AC3 lines, naming the
  variable, never its value; no exception text. Web host start-up exceptions now reach the console (full text, as
  0001 accepted for storage), never an HTTP response. The startup report keeps printing valid endpoints as today.
- Outbound: InfluxDB gets at most one readiness request per 10 s while not ready, none afterwards; OTLP gets the same
  endpoints as before, now one exporter per data set.

## Decision records

- `docs/decisions/0002-invalid-observability-settings-skip-the-signal.md` (Proposed)
- `docs/decisions/0003-web-host-exports-only-its-http-instrumentation.md` (Proposed)

## Out of scope / follow-ups

- Issue: "Server health check creates an ActivitySource per request" — `ServerHealthController.cs:194` creates
  `new ActivitySource("F1-Telemetry")` on every `GET api/serverhealth` and never disposes it, so the process-wide list
  of sources grows with every health check; use `AppActivity.SrvSource.HasListeners()`.
- Issue: "InfluxDB export never starts against InfluxDB Cloud" — `ReadyAsync` is not supported by InfluxDB Cloud
  (InfluxDB.Client 5.1.0 docs), so `IsReady` would never become true there; check whether `PingAsync` should decide
  readiness, measured against Cloud.
