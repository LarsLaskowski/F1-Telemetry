# Plan: ProcessingErrors metric is tagged with the full exception text

Source: Issue #705
Tier: standard — the tags of an exported metric change (a behavior change visible to metric consumers) and the
processor base class gains state, but no security control is created, changed or removed.
Security areas touched: Logging of external data (`.squad/project.md`: processor exception text, which can carry
packet values, leaves the service today as a tag of the OTLP-exported `f1telemetry.processing_errors` metric; the
change removes it there and keeps it in the log)

## Problem / root cause

`PacketProcessor.ProcessPacket` (`F1Server.Service/Runtime/PacketProcessor.cs:575-580`) counts a failed processor
with `ProcessingErrors.Add(1, new KeyValuePair<string, object?>("LastError", processor.LastException))`.
`LastException` is `ex.ToString()` (message and stack trace) in every processor, so every distinct text becomes a
time series of its own: unbounded cardinality for the exporter and the metrics backend. The processor base class
(`F1Server.Service/Processors/BaseProcessor.cs:80`) has no bounded form of the failure to tag with.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The processor failure is tagged with the full text | `PacketProcessor.cs:579` (the issue's "around line 457" has moved) | confirmed |
| 2 | `LastException` is `ex.ToString()` in every processor | `grep -rn "LastException = " F1Server.Service`: 9 processors (Motion, LapData, Participants, CarTelemetry, SessionHistory, CarStatus, Session, LapPositions, FinalClassification), one reset at the start of `Process` and one assignment in one `catch` each; no other writer, the tests only read it | confirmed |
| 3 | The other two uses of the counter are bounded | `PacketProcessor.cs:334` tags `LastError` with `HeaderRejectionCode` (an enum), `:371` tags `PacketType` (the issue's "around line 295") | confirmed |
| 4 | Every processor already logs the full exception in that `catch` | Motion `ErrorProcessingMotionPacket(ex)`, LapData `ErrorProcessingPacket(ex)`, SessionHistory `ErrorProcessingSessionHistoryPacket(ex)`, the other six `Logger?.LogError(ex, …)`; `PacketProcessor` logs no processor failure itself | confirmed |
| 5 | `LastError` keeps its consumers of the full text | `TelemetryClient.cs:289,862,886-895` (event, span tag, log) | confirmed |
| 6 | `LastException` is `null` until the first `Process` call | `BaseProcessor.cs:80` has no initializer; CS8618 is only a suggestion (`.editorconfig:587`) | confirmed |
| 7 | `LapDataProcessorMissingLapEntryReturnsFalse` fails with a `NullReferenceException` | `LapDataProcessorTests.cs:447-464` sets `LapData[0] = null!`; `LapDataProcessor.ProcessLap` dereferences `lapInfo.CurrentDriverStatus` first (`LapDataProcessor.cs:649`), read | confirmed |
| 8 | Each `AppMetrics` has its own `Meter`, and the tests run sequentially | `AppMetrics.cs:102` (instance property `MetricsMeter`), `F1Server.Tests/TestInitializer.cs:7` `[assembly: DoNotParallelize]` | confirmed |
| 9 | Tests can call internal members of `F1Server.Service` | `PacketProcessor.cs:24` `InternalsVisibleTo("F1Server.Tests")` | confirmed |

Fact 4 means no log call is added (issue item 3); fact 6 is a related defect the initializer below fixes; fact 8
means a `MeterListener` filtered on the test's own `ProcessingErrors` instrument sees only that test's measurements.

## Acceptance criteria

- AC1: When a processor fails with an exception, `ProcessingErrors` receives exactly one measurement of `1` whose
  tags are exactly `PacketType` (the `PacketTypes` value of the processed packet, as at `PacketProcessor.cs:371`) and
  `ErrorType` (the exception's `GetType().Name`, e.g. `InvalidOperationException`); no tag value contains the
  exception message or stack trace. Code path: `PacketProcessor.RecordProcessorError`.
- AC2: `PacketProcessor.LastError` still carries the processor's full `LastException` text (`ex.ToString()`).
- AC3: A processor that reports a failure without exception text adds no measurement and leaves `LastError` as it
  was (today's behavior, kept by the same early return).
- AC4: `BaseProcessor.SetLastException(ex)` sets `LastException` to `ex.ToString()` and `LastExceptionType` to
  `ex.GetType().Name`; `ClearLastException()` sets both to `string.Empty`; a new processor has both empty.
- AC5: A real processor that fails records `LastExceptionType` (`LapDataProcessor`, missing lap entry:
  `NullReferenceException`), and its next successful `Process` call clears it.
- AC6: Every processor sets and resets both properties only through the two helpers (no direct assignment remains),
  and each `catch` keeps its existing log call of the full exception.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `PacketProcessorRecordProcessorErrorTagsPacketTypeAndErrorType` | `F1Server.Tests/PacketProcessorLastErrorTests.cs` |
| AC2 | `PacketProcessorRecordProcessorErrorKeepsFullTextInLastError` | `F1Server.Tests/PacketProcessorLastErrorTests.cs` |
| AC3 | `PacketProcessorRecordProcessorErrorWithoutExceptionRecordsNothing` | `F1Server.Tests/PacketProcessorLastErrorTests.cs` |
| AC4 | `BaseProcessorSetLastExceptionRecordsTextAndTypeName`, `BaseProcessorClearLastExceptionResetsTextAndTypeName`, `BaseProcessorNewProcessorHasNoLastException` | `F1Server.Tests/Processors/BaseProcessorTests.cs` |
| AC5 | `LapDataProcessorMissingLapEntryRecordsExceptionType`, `LapDataProcessorSuccessAfterFailureClearsExceptionType` | `F1Server.Tests/Processors/LapDataProcessorTests.cs` |
| AC6 | check: the compiler (both setters `private`, so a processor cannot assign them) and the Reviewer in step 8: `grep -rn "LastException\(Type\)\? = " F1Server.Service` hits only `BaseProcessor.cs`, and the diff of each processor's `catch` changes only the assignment line | — |

Test details for the Tester: AC1–AC3 build the processor under test with `TestableProcessor` and call its new
wrapper of `SetLastException` with an exception whose message is a distinctive marker (e.g.
`new InvalidOperationException("marker-705 secret text")`); AC1 listens with a `MeterListener` that enables only
`ReferenceEquals(instrument, appMetrics.ProcessingErrors)` of the `AppMetrics` the test created (fact 8), and asserts
the tag keys, both values and that no tag value's string contains the marker. `CreatePacketProcessor` is adapted to
let the test reach its `AppMetrics`.

## Approach

1. `BaseProcessor` (Properties region): `LastException` gets a `private` setter and the initializer `string.Empty`
   (fact 6); new `LastExceptionType` beside it, same form. Two protected helpers (Methods region) are the one shared
   home of the state handling the nine processors need identically: `SetLastException` assigns
   `exception.ToString()` and `exception.GetType().Name`, `ClearLastException` assigns `string.Empty` to both.
2. Each of the nine processors (fact 2): `LastException = string.Empty;` → `ClearLastException();`,
   `LastException = ex.ToString();` → `SetLastException(ex);` — in the same place, nothing else in the `catch`
   changes (the log call stays, fact 4). This is the issue's "set in the same catch blocks", through one helper.
3. `PacketProcessor`: new internal `RecordProcessorError(PacketTypes packetType, BaseProcessor processor)`: returns
   when `processor.LastException` is null or white space (AC3); otherwise sets `LastError = processor.LastException`
   and calls `ProcessingErrors.Add(1, new KeyValuePair<string, object?>("PacketType", packetType), new
   KeyValuePair<string, object?>("ErrorType", processor.LastExceptionType))` through `_appData?.AppMetrics?`. In
   `ProcessPacket` the block at lines 575-580 becomes `if (isProcessed == false) { RecordProcessorError(packetHeader.PacketType, processor); }`.
   No new instrument (`AppMetrics` unchanged), no new log call.
4. Order for the skeleton (step 4): the new property and the three methods with `NotImplementedException` bodies;
   `LastException` keeps its public setter until step 6, because the processors still assign it directly then. The
   Dev makes it `private` in step 6 together with the processor edits.

Early draft PR: no

## Options considered

- Chosen: tags `PacketType` and `ErrorType` (exception type name), as the issue requires.
- Keep the tag key `LastError` and put the type name in it (dashboards grouping by `LastError` keep their key): lost —
  the key already carries header rejection codes (`PacketProcessor.cs:334`), so one dimension would mix two value
  sets, and the processor failure would lose its packet type.
- `GetType().FullName` instead of `Name`: lost — bounded either way, but longer values for no gain (the issue asks for
  the name; the rejection codes are short names too).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Processors/BaseProcessor.cs` | `LastExceptionType`, the two helpers, private setter and initializer |
| `F1Server.Service` | the nine `Processors/*Processor.cs` of fact 2 | the two assignments replaced by helper calls |
| `F1Server.Service` | `Runtime/PacketProcessor.cs` | `RecordProcessorError`, call in `ProcessPacket` |
| `F1Server.Tests` | see *Test files* | new tests, `TestableProcessor` wrappers |

## Signatures (for the Dev's skeleton)

- `public string LastExceptionType { get; private set; } = string.Empty;` (`BaseProcessor`)
- `protected void SetLastException(Exception exception)` (`BaseProcessor`)
- `protected void ClearLastException()` (`BaseProcessor`)
- `internal void RecordProcessorError(PacketTypes packetType, BaseProcessor processor)` (`PacketProcessor`)
- Changed in step 6, not in the skeleton: `public string LastException { get; private set; } = string.Empty;`

Names checked against *Writing code* in `.squad/stack.md`: no nested type, at most two parameters, no keyword name.

## Test files

- `F1Server.Tests/PacketProcessorLastErrorTests.cs` (AC1–AC3), `F1Server.Tests/Processors/BaseProcessorTests.cs`
  (AC4), `F1Server.Tests/Processors/LapDataProcessorTests.cs` (AC5).
- `F1Server.Tests/Processors/TestableProcessor.cs` (Tester, step 5): public wrappers `InvokeSetLastException(Exception
  exception)` and `InvokeClearLastException()`, its class summary updated.

Existing test code that calls a changed signature: none — the tests only read `LastException`
(`CarStatusProcessorTests.cs:258`, `LapPositionsProcessorTests.cs:81,95,109`, `LapDataProcessorTests.cs:383,463`,
`FinalClassificationProcessorTests.cs:325`, `MotionProcessorTests.cs:388`), which still compiles and holds.

Coverage note: the new `SetLastException(ex)` line in the `catch` of processors whose failure no test forces yet is a
changed, uncovered line; if the *Coverage gate* falls short, the Tester's coverage pass forces an exception in further
processors (the issue's "processor test that forces an exception").

Files no unit test can cover: none.

## Areas

- `docs/areas/observability.md` (1727 words, +about 25 words): the *Metrics* table row of
  `f1telemetry.processing_errors` says which tags each failure kind carries — a rejected header `LastError` (its
  rejection code), an unconverted packet `PacketType`, a failed processor `PacketType` and `ErrorType` (the exception's
  type name).

## Documentation updates

- `docs/areas/observability.md` (Dev): the row above, against the code as built.
- Sweep: `README.md:220` describes the counter without tags (no change); `docs/ARCHITECTURE.md` names no metric tag
  (no change); no changelog file exists; `docs/UNIT_TESTS.md` lists no `TestableProcessor` (no change).

## Architecture check

No guarantee of `.squad/project.md` or `docs/ARCHITECTURE.md` is touched: the existing `AppMetrics` instrument stays
(the *Observability* rule to extend existing instruments), the processor selection and the packet flow are
unchanged.

## Security considerations

- [x] No limits: the change parses no input.
- [x] No exception reaches a user-visible message newly: `LastError` keeps the full text for its existing consumers
  (fact 5), the metric export loses it. Still unchanged and out of scope: the full text in trace status descriptions
  (`BaseProcessor.RecordSlowProcessingActivity`, the `catch` blocks with `SetStatus(Error, ex.ToString())`) and the
  span attribute `f1.packet_process_error` (`TelemetryClient.cs:893`) — span attributes create no metric series.

## Decision records

- none: the issue prescribes the tags; no guarantee, architecture or real trade-off beyond the alternatives above.

## Out of scope / follow-ups

- The header-rejection measurement keeps its tag key `LastError` (`PacketProcessor.cs:334`): bounded, and renaming it
  would break existing dashboards without fixing a defect.
- Exception text in spans (see *Security considerations*).

## Challenge notes

Plan challenge for issue #705, `/home/user/F1-Telemetry/specs/issue-705/plan.md`. The plan holds up apart from one minor gap in the tests.

**What I checked and found to be true:**
- **The call site:** `PacketProcessor.cs:575-580` tags the counter with the key `LastError` and the full `processor.LastException` as its value. The other two uses of the counter at `:334` and `:371` are bounded.
- **The nine processors:** a grep for `LastException` finds 9 processors, each with one reset at the start of `Process` and one assignment in its `catch`. Their `catch` blocks keep the log call (Motion `:125`, LapData `:787`). `BaseProcessor.cs:80` has no initializer. No other writer exists, and the tests only read the property.
- **Test plumbing:** `TestableProcessor` exists. `CreatePacketProcessor` builds a fresh `AppMetrics` (`PacketProcessorLastErrorTests.cs:39-50`), and each `AppMetrics` creates its own `Meter` (`AppMetrics.cs:102`).
- **The exact count in AC1:** `InitMeters` sends `ProcessingErrors.Add(0)` (`AppMetrics.cs:134`), but that happens in the constructor, before the instrument reference exists for a `ReferenceEquals` filter. So "exactly one measurement" holds if the listener starts after `AppMetrics` is created.
- **AC5 fixture:** it matches the code (`LapDataProcessorTests.cs:447-464`, `LapDataProcessor.cs:649`).
- **Other tags with exception text:** a sweep of `KeyValuePair<string, object?>(` tags outside the tests finds none besides `:579`. `F1ServerDbContext.cs:597` already tags `DbErrorCount` with `ExceptionType` = `GetType().Name`. The plan follows the issue's `ErrorType`, which is fine.
- **Tier:** `standard` fits `.squad/routing.md:108`.

**Objections:**

1. minor: AC1–AC3 test `RecordProcessorError` directly through `TestableProcessor`, so nothing tests the reported call site in `ProcessPacket` (`PacketProcessor.cs:575-580`).
   - A wrong build would pass every plan-named test: for example one that adds `RecordProcessorError` but leaves the old `ProcessingErrors.Add(1, ("LastError", processor.LastException))` at `:579`, or never calls the new method.
   - The changed `if (isProcessed == false) { RecordProcessorError(...); }` line is also changed code the plan's coverage note does not mention.
   - Instruction:
     - **Reviewer:** check that `ProcessPacket` no longer contains any `ProcessingErrors.Add` and no `LastException` used as a tag, and that it calls `RecordProcessorError(packetHeader.PacketType, processor)` only when `isProcessed == false`.
     - **Tester:** in the coverage pass, if the *Coverage gate* reports that line uncovered, cover it by driving a processor failure through `PacketProcessor` rather than by calling the helper directly.
