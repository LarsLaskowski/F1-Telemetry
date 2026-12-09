# Plan: Session recording loses data on network games, PostgreSQL and late classifications

Source: Issue #728
Tier: standard — five behavior fixes in the packet processor and one repository statement; no security control is created, changed or removed.
Security areas touched: Logging of external data (a new warning names the session code and track number from the Session packet)

## Problem / root cause

The issue's line numbers have moved; the current places:

1. **Network game removal.** `PacketProcessor.RemoveInvalidSessionFromDatabase` (`F1Server.Service/Runtime/PacketProcessor.cs:705-738`)
   removes only the session row. Participants (`F1ServerDbContext.cs:524-529`) and final classifications (`:531-536`)
   reference it with `Restrict`; participants are stored for every car before the first team-41 car
   (`ParticipantsProcessor.cs:61-79`), so on a relational database the delete fails and the session stays.
2. **Raw SQL.** `CarTelemetryRepository.RemoveBySessionId` (`CarTelemetryRepository.cs:39-41`) uses unquoted
   identifiers; PostgreSQL folds them to lower case, but the PostgreSQL migrations create quoted mixed-case names.
   Used by the clean-up at the final classification (`FinalClassificationProcessor.cs:78`) and on session reuse
   (`SessionProcessor.cs:482`); the lap delete after it then fails on the `Restrict` FK from the telemetry.
3. **Final classification ending the session.** `ProcessPacketInternal` (`PacketProcessor.cs:466-487`) runs the
   processor before `FinishSession()`; `FinalClassificationProcessor.Process` (`:140-143`) requires `IsFinished`, so it
   only logs a warning and stores nothing.
4. **Hold-back.** `InternalProcessPackets` (`:386-389`) starts holding back (F1 2021+) whenever a packet finished the
   session — also the Final Classification packet itself (consequence of 3) — and only a Final Classification packet
   ends it (`:200-203`). A session change does not: the next sessions' packets are queued too.
5. **Unknown track.** `SessionProcessor.CreateNewSession` (`:67-77`) leaves `TrackId` 0 when the track number is not
   in the track list; no track has id 0, so the insert violates the required FK. It fails on every Session packet
   (cache miss each time), flooding the log, and the session is not recorded.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | Session→Participants and Session→FinalClassifications are `Restrict`; Participant→Laps and Lap→CarTelemetries `Restrict`; Participant→FinalClassifications and Session→SessionAttributes `Cascade` | `F1ServerDbContext.cs:524-550`; PostgreSQL snapshot `:6630-6633`, `:6726-6772`, `:6791-6795` | confirmed |
| 2 | The removal deletes only the session row | `PacketProcessor.cs:713` | confirmed |
| 3 | PostgreSQL tables and columns are quoted mixed case (`"CarTelemetries"`, `"Laps"`, `"IsInvalidLapTime"`); no naming convention is configured | `InitialCreate.cs:190,220`, `Update6.cs:22` (PostgreSQL); no `SnakeCase` in `F1Server.Db*`; PostgreSQL folds unquoted identifiers to lower case (its documentation, *Identifiers and Key Words*) | confirmed |
| 4 | The statement fails on PostgreSQL and the delimited one runs, `@p0` included | to verify: manual check of AC1/AC2 below, Tester, after step 6 | unverified |
| 5 | Each provider's `ISqlGenerationHelper.DelimitIdentifier` delimits with `"…"` (Npgsql), `[…]` (SQL Server), `` `…` `` (MySQL) | to verify: the AC2 tests, Tester, step 5 | unverified |
| 6 | The Final Classification processor needs a finished session and is called before `FinishSession` | `PacketProcessor.cs:479-487`, `FinalClassificationProcessor.cs:142` | confirmed |
| 7 | Hold-back starts on any finishing packet of F1 2021+ and ends only with a Final Classification packet | `PacketProcessor.cs:200-203`, `:382-389` | confirmed |
| 8 | Held-back Session History packets are evaluated against a finished session | `SessionHistoryProcessor.cs:532-543` (no `IsFinished` check) | confirmed |
| 9 | Seeded tracks have ids from 1 (track numbers 0–32, 39–42); `TrackId` 0 has no track | `TrackSeedConfiguration.cs:23-24` | confirmed |
| 10 | A failed session insert repeats on every Session packet | `SessionProcessor.cs:576-583` (cache miss), `:285-294` | confirmed |
| 11 | The user's delete (`SessionService.DeleteSessionAsync`) is async and leaves the session cache entry; a session assigned to a championship cannot be deleted (`ChampionshipTracks` FKs `NoAction`) | `SessionService.cs:401-439`; snapshot `:6685-6703`; related defects, *Out of scope* | confirmed |
| 12 | Tests run on the InMemory provider, which enforces no FK and runs no raw SQL | `TestInitializer.cs`, `CarTelemetryRepository.cs:37-49` | confirmed |

## Acceptance criteria

- AC1: When a recorded session is removed as a network game (a Participants packet names a team-41 car), its car
  telemetry, laps, final classifications, participants and session attributes are removed, then the session row; the
  session runtime data is cleared and `LastError` stays empty.
- AC2: The telemetry clean-up statement delimits every table and column with the provider's own quoting. PostgreSQL:
  `DELETE FROM "CarTelemetries" WHERE "LapNumberId" IN (SELECT "Id" FROM "Laps" WHERE "SessionId" = @p0)`, invalid
  lap times only: `DELETE FROM "CarTelemetries" WHERE "LapNumberId" IN (SELECT "Id" FROM "Laps" WHERE "SessionId" = @p0 AND "IsInvalidLapTime" = 1)`;
  SQL Server the same with `[…]`, MariaDB / MySQL with backticks.
- AC3: A Final Classification packet that finishes the recorded session (no `SEND` before it) is stored: after it the
  session is finished and has final classification rows for its participants.
- AC4: From F1 2021 on: (a) after a Final Classification packet finished the session, later packets are not held
  back (`QueuedPackets` stays 0); (b) packets held back after a `SEND` are released by the first packet of another
  session: `QueuedPackets` is 0 after it and the new session is recorded from its recordable Session packet.
- AC5: A recordable Session packet whose track number is not in the track list records nothing: no session row with
  its session code, `Session` stays `null`, and `UnknownTrackSessionNotRecorded` is logged once per session code
  however many Session packets arrive.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `PacketProcessorProcessPacketNetworkGameRemovesSessionDependants`; manual: the Tester, check below | `F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs` |
| AC2 | `CarTelemetryRepositoryCreateRemoveBySessionIdStatementPostgreSqlQuotesIdentifiers`, `CarTelemetryRepositoryCreateRemoveBySessionIdStatementInvalidLapTimesOnlyPostgreSqlQuotesIdentifiers`, `CarTelemetryRepositoryCreateRemoveBySessionIdStatementSqlServerBracketsIdentifiers`, `CarTelemetryRepositoryCreateRemoveBySessionIdStatementMySqlBackticksIdentifiers`; manual: the Tester, check below | `F1Server.Tests/Repositories/CarTelemetryRepositoryTests.cs` |
| AC3 | `PacketProcessorProcessPacketFinalClassificationEndingSessionStoresClassification` | `F1Server.Tests/Runtime/PacketProcessorSessionEndTests.cs` |
| AC4 | `PacketProcessorProcessPacketAfterFinalClassificationEndingSessionHoldsNothingBack`, `PacketProcessorProcessPacketNewSessionAfterSessionEndReleasesHeldBackPackets` | `F1Server.Tests/Runtime/PacketProcessorSessionEndTests.cs` |
| AC5 | `PacketProcessorProcessPacketUnknownTrackRecordsNoSession`, `PacketProcessorProcessPacketUnknownTrackWarnsOncePerSession` | `F1Server.Tests/Runtime/PacketProcessorUnknownTrackTests.cs` |

Test inputs: F1 2025 recorded packets. AC1 processes the unmodified Participants packet first (stores participants)
and adds a lap, a telemetry row and a final classification row for the session through the repositories, then the
team-41 packet. The `SEND` event is the `SessionStart` sample with its event code replaced; AC5 sets the track byte of
`F1-2025-MelbourneRace-SessionFirst.packet` to 99 and checks the event name with `RecordingLogger`. Shared helpers
(start a session, build the `SEND` packet) go into `PacketProcessorTestPackets`, not one copy per file. Every test
uses its own session code (shared InMemory database and static caches).

**Manual check (AC1, AC2, relational FKs):** on the stamped head, before step 8, the Tester starts a scratch
PostgreSQL 16 cluster from the server installed in the session (`/usr/lib/postgresql/16/bin`, `initdb` in the
scratchpad), and in a scratch worktree points the test run at it (`F1SERVER_DATABASE_TYPE` of PostgreSQL in
`TestInitializer`, `F1SERVER_DB_*`), runs the AC1 test and the `CarTelemetryRepositoryRemoveBySessionId*` tests, on the
base commit and on the head, and reports both results (expected: base fails, head passes). Nothing of it is committed.
Where `TestData.PrepareDatabase` fails on PostgreSQL, the Tester reports it and runs the same scenarios as a scratch
test against the migrated database.

## Approach

**AC1** — `RemoveInvalidSessionFromDatabase` first calls `DatabaseWriter.Flush()` (as `FinalClassificationProcessor`
does), then a new private static `RemoveSessionWithDependants(RepositoryFactory dbFactory, long sessionDbId)` in
`PacketProcessor` removes, stopping at the first failure: telemetry (`CarTelemetryRepository.RemoveBySessionId`), laps,
final classifications, participants, session attributes (each `RemoveWhere` on `SessionId`, `-1` is a failure), then
the session (`SessionRepository.Remove`). The caches and the session list are handled as today.

**AC2** — `RemoveBySessionId` builds its relational statement with
`CreateRemoveBySessionIdStatement(GetDbContext().GetService<ISqlGenerationHelper>(), invalidLapTimesOnly)`; the
statement keeps today's shape and `@p0`, only each identifier passes through `DelimitIdentifier`. The InMemory branch
is unchanged.

**AC3** — In `ProcessPacketInternal`, when `PreProcessEvents` reports the end and the packet is a Final Classification,
`FinishSession()` runs before the processor; for every other finishing packet it stays after it. Finishing still
happens once.

**AC4** — (a) `InternalProcessPackets` starts holding back only when the finishing packet is no Final Classification.
(b) In `ProcessPacket`, before the session id bookkeeping: when holding back and the packet's session id differs,
holding back stops and the held packets are evaluated in arrival order against the still current (finished) session,
then the new packet is processed as usual. The drain loop moves from `ProcessQueuedPackets` into a private
`ProcessHeldBackPackets()` both paths call. Rules: decision record 0010.

**AC5** — In `CheckNewSession`, a recordable Session packet whose track number `TrackRepositoryCache.GetByTrackNumber`
does not know logs `UnknownTrackSessionNotRecorded`, clears `_waitingForFirstSessionPacket` and `_isNewSession` and
creates no `SessionRuntimeData`; nothing of the session is evaluated until the session id changes. `SessionProcessor`
is not changed (its direct `LogError` calls would bring CA1848, pending in #712, into the gate). Rules: decision
record 0009.

No new user-visible output beyond the log line.

Early draft PR: no

## Options considered

- AC1: **Cascade deletes in the schema** — a migration per provider, and SQL Server rejects Session→Participants
  `Cascade` beside Session→FinalClassifications (multiple cascade paths through Participant→FinalClassifications).
  **Reuse `SessionService.DeleteSessionAsync`** — async inside the processor's lock (sync-over-async), and it relies
  on database cascades the InMemory tests do not model.
- AC2: **EF Core `ExecuteDelete` instead of raw SQL** — changes the generated statement on SQL Server and MariaDB that
  work today (the Microting MySQL fork's translation of the join or subquery is unverifiable in the session).
  **Lower-case names on PostgreSQL** — wrong: the tables are quoted mixed case.
- AC3: **Let the processor accept an unfinished session** — its invalid-lap clean-up is only safe once no more laps are
  recorded.
- AC4, AC5: the alternatives are in records 0010 and 0009.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Service` | `Runtime/PacketProcessor.cs` | AC1, AC3, AC4, AC5 |
| `F1Server.Service` | `Runtime/PacketProcessorLog.cs` | new message (AC5) |
| `F1Server.Db` | `Entity/Repositories/CarTelemetryRepository.cs` | AC2 |

## Signatures (for the Dev's skeleton)

- `CarTelemetryRepository`, region `Static methods`:
  `internal static string CreateRemoveBySessionIdStatement(ISqlGenerationHelper sqlGenerationHelper, bool invalidLapTimesOnly)`
- `PacketProcessorLog` (source-generated, so the skeleton adds it for real):
  `[LoggerMessage(EventId = 12, Level = LogLevel.Warning, Message = "Session {SessionId} is not recorded: track number {TrackNumber} is unknown")]`
  `public static partial void UnknownTrackSessionNotRecorded(this ILogger logger, ulong sessionId, int trackNumber);`

The private members (`RemoveSessionWithDependants`, `ProcessHeldBackPackets`) are in *Approach*. Names and parameter
counts were checked against *Writing code* in `.squad/stack.md`.

## Test files

`F1Server.Tests/Runtime/PacketProcessorInvalidSessionTests.cs`, `F1Server.Tests/Repositories/CarTelemetryRepositoryTests.cs`,
`F1Server.Tests/Runtime/PacketProcessorSessionEndTests.cs` (new), `F1Server.Tests/Runtime/PacketProcessorUnknownTrackTests.cs`
(new), helpers in `F1Server.Tests/Runtime/PacketProcessorTestPackets.cs`.

Existing test call sites of a changed signature: none. `PacketProcessorSessionChangeTests.PacketProcessorProcessPacketFinishedSessionInvalidatesSessionList`
ends a session with a Final Classification packet (AC3's input); its assertions (finished, list version +1) still hold,
so it stays unchanged — the Tester confirms in step 5.

Files no unit test can cover: none.

## Areas

- `docs/areas/telemetry-ingestion.md` (1964 words, +110): unknown track rule and network game removal under
  *Session change detection*; the hold-back (when it starts, what ends it, order of evaluation).
- `docs/areas/sessions.md` (2322 words, +15): the final classification is also stored when its packet finishes the
  session.

## Documentation updates

- The two area documents above (Dev), each linking its record under *Related decisions*.
- `docs/areas/observability.md`: none — it lists no log events (checked).
- `docs/ARCHITECTURE.md`: none — the pipeline steps do not describe the hold-back or the removal (checked).

## Architecture check

Multi-database support: AC2 makes the statement valid on all three providers without provider branches; no schema
change. The packet pipeline and the per-session processor cache are unchanged.

## Security considerations

- [ ] No limits.
- [ ] Exceptions reaching a user-visible message: none. The new warning logs two packet integers (session code, track
  number), no text from the packet.

## Decision records

- `docs/decisions/0009-sessions-on-unknown-tracks-are-not-recorded.md` (Proposed)
- `docs/decisions/0010-held-back-packets-are-released-by-the-next-session.md` (Proposed)

## Out of scope / follow-ups

Proposed issues for the orchestrator:

- **Removed sessions stay in the session cache** — `SessionRepositoryCache` keeps an entry after the network-game
  removal and after `DeleteSessionAsync`; a reused session code then updates a deleted row and its participant
  inserts fail.
- **A session assigned to a championship cannot be deleted** — `ChampionshipTracks` references sessions with
  `NoAction`; `DeleteSessionAsync` then returns `false` on a relational database, undocumented.

## Challenge notes

Devil's Advocate, mode `plan`, issue #728. I checked `/home/user/F1-Telemetry/specs/issue-728/plan.md` against the issue, the code and decision records 0009 and 0010. The plan holds up.

**What I checked and found correct:**
- **Root causes.** All five match the code:
  - The removal deletes only the session row (`F1Server.Service/Runtime/PacketProcessor.cs:713`).
  - The foreign keys are `Restrict` (`F1Server.Db/Entity/F1ServerDbContext.cs:524-550`).
  - The raw SQL uses unquoted names (`F1Server.Db/Entity/Repositories/CarTelemetryRepository.cs:40-41`), and the PostgreSQL migration creates `IsInvalidLapTime` as a quoted `int` column (`Update6.cs:22`).
  - The Final Classification processor runs before `FinishSession()` (`PacketProcessor.cs:479-487`) and needs `IsFinished` (`FinalClassificationProcessor.cs:142`).
  - Hold-back ends only on a Final Classification packet (`PacketProcessor.cs:200-203`).
  - On an unknown track, `TrackId` stays 0 (`SessionProcessor.cs:67-77`).
- **Sibling paths.** `CarTelemetryRepository.RemoveBySessionId` is the only raw SQL outside the migrations (searched for `ExecuteSqlRaw`, `FromSqlRaw` and SQL string literals). Both of its callers (`FinalClassificationProcessor.cs:78`, `SessionProcessor.cs:482`) are covered. The user's delete (`SessionService.RemoveLapDataAsync`) uses `RemoveRangeAsync`, not the raw SQL.
- **AC1 removal order.** Telemetry, laps, final classifications, participants, session attributes, then the session. This covers every table that references these rows: `LapEntity` has a `SessionId` column but no foreign key to the session. `ChampionshipTracks` is correctly left as a follow-up.
- **AC1 test input.** The unmodified `F1-2025-Participants.packet` has team ids `8,8,1,1,…` and no 41, so the first packet stores participants and the team-41 copy then marks the session invalid (`ParticipantsProcessor.cs:61-79`).
- **AC4(b) and AC5 ordering.** Draining the held packets before the session-id bookkeeping keeps `_isNewSession` false, so `PreProcessEvents` does not set `Session = null` partway through the drain (`PacketProcessor.cs:558-571`). Clearing `_waitingForFirstSessionPacket` and `_isNewSession` in AC5 means the warning is logged once per session code.
- **Plumbing.** Log `EventId` 12 is free (1–11 are used in `PacketProcessorLog.cs`). `F1Server.Db` already has `InternalsVisibleTo("F1Server.Tests")` (`F1ServerDbContext.cs:21`), so the `internal static` statement builder is testable. `/usr/lib/postgresql/16` exists for the manual check.
- **Existing test.** `PacketProcessorSessionChangeTests.PacketProcessorProcessPacketFinishedSessionInvalidatesSessionList` processes no Participants packet, so the processor still stores nothing there and the "+1 version" assertion still holds.
- **One alternative weighed.** `RemoveWhere` already does an `ExecuteDelete` on relational providers (`RepositoryBase{TQueryable,TEntity}.cs:639-641`), so it would be a simpler AC2 fix. The plan rejects it with a reason; delimiting the identifiers is also sound, so I raise no objection.

**Objections (all minor):**

1. **minor: the AC4(b) test would pass on a build that throws the held packets away.** `QueuedPackets == 0` plus "the new session is recorded" also holds for option 2, which decision record 0010 rejects. Instruction for the Tester: in `PacketProcessorProcessPacketNewSessionAfterSessionEndReleasesHeldBackPackets`, also assert that at least one held packet was evaluated against the finished session, through something visible in the database. For example, a held Session History packet changes the stored laps of the finished session's participants; this needs a Participants packet processed earlier. `Session` itself cannot be used because it is reset when the new session starts (`PacketProcessor.cs:569`). I have not checked a fixture for this, so it is stated as intent and not as an exact count.

2. **minor: the plan does not give AC3's test inputs.** `FinalClassificationProcessor.Process` also requires `sessionRuntimeData.HasParticipants` (`FinalClassificationProcessor.cs:143`). The existing session-end test sends no Participants packet, so a copy of it would store no rows even after the fix. Instruction for the Tester: in `PacketProcessorProcessPacketFinalClassificationEndingSessionStoresClassification`, process the unmodified `F1-2025-Participants.packet` after the session packets and before `F1-2025-FinalClassification.packet`. Then assert that classification rows exist for the session, with no exact count.

3. **minor: the AC2 tests should not create the providers' SQL helpers directly.** `SqlServerSqlGenerationHelper`, `NpgsqlSqlGenerationHelper` and the MySQL provider's helper are all in `*.Storage.Internal` namespaces. Using them directly raises EF1001, and with `TreatWarningsAsErrors` that breaks the test build. Instruction for the Tester: get each `ISqlGenerationHelper` through `GetService<ISqlGenerationHelper>()` on a plain `DbContext` set up with `UseSqlServer`, `UseNpgsql` or `UseMySql` and a dummy connection string, which opens no connection. For MySQL, pass a fixed server version (for example `new MySqlServerVersion(new Version(8, 0))`), never `ServerVersion.AutoDetect`, which connects to a server.
