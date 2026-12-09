# Measurements: issue #728

Manual relational check of AC1 and AC2 (Tester, mode `coverage`). Scratch PostgreSQL 16.x cluster
(`/usr/lib/postgresql/16/bin`, `initdb` in the scratchpad, trust authentication, port 54329, one empty database per
run), schema created by the PostgreSQL migrations (`Database.Migrate()` in `InitDatabase`). Two scratch worktrees,
nothing committed: `TestInitializer` with `F1SERVER_DATABASE_TYPE=3`, `F1SERVER_DB_HOST=127.0.0.1:54329` and without
the track seeding (the migrations seed the tracks); `TestData.PrepareDatabase` runs on PostgreSQL unchanged.
"Base" is `812329b` (the new tests on the skeleton, the production behavior of `origin/main`), "head" is the work head.

The two existing `CarTelemetryRepositoryRemoveBySessionId*` tests cannot run on PostgreSQL: they add laps for session
and participant ids that do not exist (430100 ...), which the relational foreign keys refuse in `AddLapWithTelemetry`.
Their scenarios ran as scratch tests (`ScratchPgTests`, not committed) against a real session and participant: one
valid and one invalid lap with telemetry each, `RemoveBySessionId(id, true)` and `RemoveBySessionId(id)`.

| Test (fresh database each) | Base | Head |
| -------------------------- | ---- | ---- |
| `PacketProcessorProcessPacketNetworkGameRemovesSessionDependants` (AC1) | fails: session not removed | passes |
| scratch `RemoveBySessionId` invalid laps only (AC2) | fails | passes |
| scratch `RemoveBySessionId` all laps (AC2) | fails | passes |
| the four `CreateRemoveBySessionIdStatement*` tests (AC2) | fail (skeleton throws) | pass |

PostgreSQL server log, base: `ERROR: relation "cartelemetries" does not exist` for
`DELETE FROM CarTelemetries WHERE LapNumberId IN (SELECT Id FROM Laps WHERE SessionId = $1)` (fact 4, the unquoted
identifiers are folded to lower case); then `update or delete on table "Laps" violates foreign key constraint
"FK_CarTelemetries_Laps_LapNumberId"` (telemetry stays, the lap delete fails) and
`update or delete on table "Sessions" violates foreign key constraint "FK_Participants_Sessions_SessionId"` (the session
row alone cannot be removed). Head: no error in the server log; the delimited statement with `@p0` ran
(`ExecuteRawSql`, relational path), and the AC1 test found telemetry, laps, final classifications, participants,
attributes and session removed with `LastError` empty.

Facts: 4 confirmed (the statement fails on PostgreSQL, the delimited one runs, `@p0` included). 5 confirmed: the
`ISqlGenerationHelper` of `UseNpgsql`, `UseSqlServer` and `UseMySql` delimit with `"..."`, `[...]` and backticks (the
AC2 tests pass on the head), and on the real PostgreSQL the head statement is accepted.
