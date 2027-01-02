# Plan result, issue #739

Tier: `patch`. The fix replaces one expression with an equivalent one (same source name, same listeners, same result and log record) and adds one test. It has no new API, dependency, permission or schema change.

Security areas touched: none. `GET api/serverhealth` keeps its route, verb, anonymity, status codes and body. None of the types named under "Anonymous Web API" in `.squad/project.md` changes.

Grouping: single issue.

## Root cause and verified facts

- **The claim is correct, with one restriction.** `ServerHealthController.CheckTracing` runs `new ActivitySource("F1-Telemetry")` and never disposes it. This happens only when `IsTracingConfigured` is true, the database is initialized and the server is receiving. A deployment without an OTLP traces endpoint does not leak. (Read in the controller.)
- **Why it leaks:** .NET keeps every undisposed `ActivitySource` in a process-wide list, and the image's Docker health check calls this endpoint periodically. (Library behavior known, not measured here. The new test shows the creation itself, by failing on the unfixed head.)
- **The shared source exists.** `AppActivity.SrvSource` (`F1Server.Core/Observability/AppActivity.cs`) is a static `ActivitySource("F1-Telemetry", "1.0")`. No code disposes it.
- **The result is equivalent.** `ObservabilityConfiguration.ConfigureTracing` subscribes with `.AddSource(ServiceInformation.ServiceName)`, which is `"F1-Telemetry"`. It matches by name, so the source version `1.0` does not matter.
- **No new reference is needed.** `F1Server.WebApi` already references `F1Server.Core`, and the other controllers already use `AppActivity`.
- **No sibling defect.** The search for `ActivitySource` and `new Meter(` in production code found no other per-request creation.
- **No existing diagnostics.** The *Analyzer gate*, run in a scratch worktree with a comment-only touch of both files, reported 0 diagnostics in them. The edits themselves were not built.

## Exact edits (orchestrator)

File: `/home/user/F1-Telemetry/F1Server.WebApi/Controllers/ServerHealthController.cs`. Keep the BOM, the CRLF line endings and the missing newline at the end of the file (RH5603 rejects one).

1. Replace the `using` block at the top. `System.Diagnostics` has no other use in the file.

   Old:
   ```csharp
   using System.Diagnostics;

   using F1Server.Data;
   ```
   New:
   ```csharp
   using F1Server.Core.Observability;
   using F1Server.Data;
   ```

2. In `CheckTracing`:

   Old:
   ```csharp
                   var activitySource = new ActivitySource("F1-Telemetry");

                   isTracingEnabled = activitySource.HasListeners();
   ```
   New:
   ```csharp
                   isTracingEnabled = AppActivity.SrvSource.HasListeners();
   ```

`CheckTracing` gets two lines shorter, so no method-length limit is at risk.

## The one new test (`squad-tester`, before the edits, on the unfixed head)

File: `/home/user/F1-Telemetry/F1Server.Tests/WebApi/Controllers/ServerHealthControllerTests.cs`. Insert it directly after `ServerHealthControllerGetConfiguredTracingWithListenerReturnsOk`; no new `using` is needed.

```csharp
    /// <summary>
    /// Verifies that the tracing check uses the shared activity source instead of creating one per request
    /// </summary>
    [TestMethod]
    [TestCategory("AC1")]
    public void ServerHealthControllerGetConfiguredTracingCreatesNoActivitySource()
    {
        var appData = CreateReceivingAppData();
        var knownSources = new HashSet<ActivitySource>();

        appData.IsTracingConfigured = true;

        using var listener = new ActivityListener { ShouldListenTo = knownSources.Add };

        ActivitySource.AddActivityListener(listener);

        CreateController(appData).Get();

        Assert.IsEmpty(knownSources.Where(source => source.Name == AppActivity.SrvSource.Name && source != AppActivity.SrvSource), "The health check should not create an activity source of its own!");
    }
```

- **How it works:** .NET asks `ShouldListenTo` once for every existing source and once for every source created later, so the set holds every source the request creates.
- **Why the filter:** it excludes the shared source and unrelated sources, so the test also works alone, when `AppActivity` is first initialized during the request.
- **Isolation:** the test assembly is `[DoNotParallelize]`.
- **Expected:** it fails on the unfixed head and passes after the edits.

**Line budget:** about 28 of 30 changed lines (7 in the controller, 21 in the test). The Tester adds no other line. If *Format* or an analyzer fix pushes the diff past 30, do not add this test as a separate method. Put the `HashSet`, the `ShouldListenTo = knownSources.Add` listener, the assertion and the `AC1` category into `ServerHealthControllerGetConfiguredTracingWithListenerReturnsOk` instead, about 7 changed lines there.

## Acceptance criteria and their checks

| Id | Criterion | Check |
| -- | --------- | ----- |
| AC1 | With tracing configured, `GET api/serverhealth` creates no `ActivitySource`; the check uses `AppActivity.SrvSource`. | New test `ServerHealthControllerGetConfiguredTracingCreatesNoActivitySource` |
| AC2 | With tracing configured and a listener on the `F1-Telemetry` source, the endpoint still answers `200`. | Existing `ServerHealthControllerGetConfiguredTracingWithListenerReturnsOk`, unchanged |
| AC3 | With tracing configured and no listener, the endpoint still answers `400` and logs `NoActivitySourceListeners`; it also answers `400` without a logger. | Existing `ServerHealthControllerGetUnhealthyStateWritesLogRecord` and `ServerHealthControllerGetWithoutLoggerReturnsBadRequest`, row `NoListeners`, unchanged |

- Edit 1 is covered by the build, edit 2 by AC1 to AC3.
- `[TestCategory]` ids `AC1` to `AC4` already in this file come from earlier issues and stay as they are.
- Gates: the *production code* row of *Gates of a patch*: *Format check*, *Analyzer gate*, *Test with coverage*, *Coverage gate*. No `--check` or `--project` is needed.

## Documentation and decisions

- **Documentation:** no update. `docs/areas/web-api.md` (*Health endpoints*), `docs/areas/observability.md` and `docs/areas/deployment.md` describe the endpoint's answers, which stay the same. `docs/ARCHITECTURE.md` only links the health checks.
- **Decision record:** none. No guarantee or architecture is touched, and no lasting choice is made.

## Options considered

- **Use `AppActivity.SrvSource` (chosen):** it is the source the server's spans really use, and it creates nothing per request.
- **Dispose the new source after each check:** lost because it still registers and removes a source on every request and duplicates the name literal.

RESULT: DONE
