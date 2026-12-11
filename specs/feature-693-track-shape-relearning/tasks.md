# Tasks: Track shapes are stored on more evidence and can be relearned

Plan: [plan.md](plan.md)

| # | Group | Task | Files | Criteria | Depends on | Owner | Done |
| - | ----- | ---- | ----- | -------- | ---------- | ----- | ---- |
| 1 | G1 | Skeleton: `float FilledRatio`, the `const float` / `const int` recorder thresholds and `int CompletedLaps` | `F1Server.Service/Tracks/TrackShapeBuilder.cs`, `F1Server.Service/Tracks/TrackShapeRecorder.cs` | AC1, AC2 | — | Dev | [x] |
| 2 | G1 | Failing tests for the store rule, completed laps, in-lap, standing car and ring buffer; adapt `TrackShapeBuilderAddSampleFullSegmentReturnsFalse` | `F1Server.Tests/Service/TrackShapeRecorderTests.cs`, `F1Server.Tests/Service/TrackShapeBuilderTests.cs` | AC1, AC2, AC3, AC4, AC5 | 1 | Tester | [x] |
| 3 | G1 | Adapt the replay test (no shape stored, outline quality from the builder) and the motion processor lap test (three laps store, one lap does not) | `F1Server.Tests/Runtime/PacketProcessorTrackShapeTests.cs`, `F1Server.Tests/Processors/MotionProcessorTests.cs` | AC8 | 1 | Tester | [x] |
| 4 | G1 | Ring buffer, filled ratio, recorder rules (thresholds, completed laps, flashback, in-lap, 0.5 m), coverage | `F1Server.Service/Tracks/TrackShapeBuilder.cs`, `F1Server.Service/Tracks/TrackShapeRecorder.cs` | AC1, AC2, AC3, AC4, AC5, AC8 | 2, 3 | Dev | [x] |
| 5 | G2 | Skeleton: `RemoveWhereAsync`, `DeleteTrackShapeAsync`, `DeleteTrackShape` with its `Route` and `HttpDelete` attributes (`DisableCors` comes with task 7), two `LoggerMessage` methods, the `const string CorsPolicyName` and `AddCorsPolicy` | `F1Server.Db/Entity/Repositories/Base/RepositoryBase{TQueryable,TEntity}.cs`, `F1Server.Service/Tracks/TrackService.cs`, `F1Server.WebApi/Controllers/TracksController.cs`, `F1Server.WebApi/Controllers/TracksControllerLog.cs`, `F1Server.WebApi/WebHosting.cs` | AC6 | 4 | Dev | [x] |
| 6 | G2 | Failing tests for the delete, the cascade in the model, relearning after a delete; test double `FailingTrackService` | `F1Server.Tests/WebApi/Controllers/TracksControllerTests.cs`, `F1Server.Tests/WebApi/Controllers/FailingTrackService.cs`, `F1Server.Tests/Repositories/TrackShapeRepositoryTests.cs`, `F1Server.Tests/Repositories/RepositoryBaseTests.cs`, `F1Server.Tests/Repositories/F1ServerDbContextTests.cs`, `F1Server.Tests/Runtime/PacketProcessorTrackShapeTests.cs`, `F1Server.Tests/WebApi/WebHostingTests.cs` | AC6, AC7 | 5 | Tester | [x] |
| 7 | G2 | Delete implementation with `[DisableCors]`, coverage | `F1Server.Db/Entity/Repositories/Base/RepositoryBase{TQueryable,TEntity}.cs`, `F1Server.Service/Tracks/TrackService.cs`, `F1Server.WebApi/Controllers/TracksController.cs` | AC6, AC7 | 6 | Dev | [x] |
| 8 | G2 | Area documents, architecture, and the exact `.squad/project.md` text reported to the orchestrator | `docs/areas/track-shapes.md`, `docs/areas/web-api.md`, `docs/ARCHITECTURE.md` | AC1–AC8 | 7 | Dev | [x] |
| 9 | G2 | Test double line in *Test doubles* | `docs/UNIT_TESTS.md` | AC6 | 6 | Tester | [x] |
| 10 | G2 | Write the reported *Anonymous Web API* line | `.squad/project.md` | AC6 | 8 | Orchestrator | [x] |
