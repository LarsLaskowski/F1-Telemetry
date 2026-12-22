# Sessions

## Scope

The recorded history of the game sessions: which sessions are recorded, what is stored for each of them (participants,
laps, car telemetry, fastest laps, final classification), when a session counts as finished, how a session is deleted,
and the REST endpoints that return this data. The web app relies on it for the session pages and the session list;
the championships, statistics and track pages build on the stored sessions (implemented in `F1Server.Service`, the
processors under `F1Server.Service/Processors` and the controllers `Sessions`, `Participants`, `FastestLap`,
`FinalClassification`, `CarTelemetry` and `Games`).

## Behavior

### Which sessions are recorded

- Sessions are recorded only when the service uses a database ([Storage](storage.md)).
- A session is identified by the game's unique session id, called the **session code** here. The service gives every
  stored session its own database id; all endpoints address a session by that database id.
- Which sessions are recordable, and when the recording of a session starts and stops, is decided by the rules in
  [Telemetry ingestion](telemetry-ingestion.md); this area describes what is stored for a recorded session.
- When a session whose session code is already stored is seen again, the stored session is reused: its laps and car
  telemetry are deleted and recorded anew, its participants are kept.
- The first packet of a supported game version (2019–2026) creates a game version entry named `F1 <year>` with the game's major and minor
  version. Whenever the packet stream switches to that game version again, the highest major and minor version seen and
  the time of last use (UTC) are updated.

### What is stored per session

- **Session:** session code, creation time (UTC), track ([Track shapes](track-shapes.md)), game version, session type,
  formula, network flag, the highest number of active cars reported, AI difficulty (from F1 2021 on), session length
  (from F1 2022 on) and whether the session is finished.
- **Session attributes:** the weather at the start and, if it changed, the last different weather; the gearbox, braking
  and steering assists at the start and, if one changed, its last value and a changed flag (from F1 2021 on); game mode
  and rule set (from F1 2022 on); the number of virtual safety car periods, safety car periods and red flags (from F1
  2023 on); the number of flashbacks used.
- **Participants:** one per driver and session, with driver, team, nationality, race number, the name the game sent,
  the car index in the packets, whether the car is human-controlled and the "my team" flag (from F1 2021 on).
  - A driver that the game does not identify as a human player is stored only when its driver id is in the driver list
    that ships with the schema. A car whose driver is not in the list is not recorded at all: no participant, laps,
    telemetry or final classification.
  - A human player is added to the driver list when first seen, keyed by game version and the driver id the game sends,
    with the name the game sent. From F1 2021 on the game sends the same driver id for every human player, so all human
    players of such a game version share one driver entry.
- **Laps:** at most one lap per participant and lap number. A lap holds lap time and the three sector times (ms; from
  F1 2023 on the whole-minute part the game sends separately is included), lap number, car position, pit status,
  result status, driver status, the tyre compound, whether the game declared the lap invalid, whether it is completed
  and whether its lap time is implausible.
  - Which laps are recorded live depends on the session type and the driver status the game reports: in practice,
    qualifying and sprint shootout sessions only flying laps; in races in-laps, out-laps and laps on track.
  - Every lap that the game's lap history reports with lap time and all three sector times flagged valid is stored
    if it is not stored yet; the times of a stored lap are corrected from the lap history.
  - A lap is **completed** when its lap time and all three sector times are greater than 0 and the lap time is at least
    the sum of the sector times.
  - A lap time is **implausible** unless the lap time and each sector time are greater than 90 % of the track's
    reference lap and sector times. A lap counts as implausible until it is completed.
  - A lap that is not finished when the car stops being on a recordable lap is removed together with its telemetry.
- **Car telemetry:** recorded only in qualifying 3, short qualifying, one-shot qualifying, race, race 2, race 3 and all
  sprint shootout sessions, for every participant (human or computer) while it is on a recordable lap. Each sample
  holds the frame identifier, lap distance, speed, throttle, brake, clutch, steering, gear, engine RPM, engine
  temperature, DRS, rev lights, and per wheel the brake temperature, tyre surface and inner temperature and tyre
  pressure. The samples of a lap are written when the car starts its next lap or the lap is completed; samples of a lap
  that is not stored are discarded.
- **Final classification:** one entry per participant with finish position, grid position, laps completed, best lap time
  (ms), total race time (s), number of penalties, penalty time, pit stops and result status. It is stored from the Final
  Classification packet, also when that packet itself finishes the session; a repeated packet updates the entries.
- When the final classification is stored, all laps of the session with an implausible lap time, including every lap
  not completed by then, are deleted together with their telemetry.

### Session lifecycle

- A recorded session is **finished** when the session end event (`SEND`) or a Final Classification packet arrives while
  it is being recorded. The finished flag is stored with the session.
- A session whose removal as a network game is still due
  ([Telemetry ingestion](telemetry-ingestion.md#session-change-detection)) is not marked finished by either of them,
  so its end does not add it to the session list.
- After a session is finished, no participants, live lap data or car telemetry are recorded for it any more; the lap
  history and the final classification are still processed.
- A session that never receives either of them stays stored as unfinished. Unfinished sessions are left out of the
  session list, the session count, the last finished session and the session counts per game; the other endpoints
  return them like finished ones.

### Deleting a session

- A session is deleted only when both its database id and its session code are given and belong to the same session.
- Deleting removes the session's car telemetry, laps, participants, final classification and session attributes, and
  the session itself. Learned track shapes are not deleted.
- A championship slot that holds the session is emptied; the other slots of the track keep their sessions.
- All steps run in one transaction inside the database provider's retry strategy: it is committed only when every step
  succeeded, otherwise it is rolled back and the result is `false`.
- The result is `true` when the session was deleted, `false` otherwise.

### Endpoints

All routes start with `api/`. Responses are JSON with camel-case field names; enumerations are sent as numbers; lap and
sector times as numbers are in milliseconds. `sessionId` and `id` in a route are the database id of a session,
`sessionCode` is the session code, `trackId` the database id of a track.

Values of `sessionType`: `0` unknown, `1`–`3` practice 1–3, `4` short practice, `5`–`7` qualifying 1–3, `8`
short qualifying, `9` one-shot qualifying, `10` race, `11` race 2, `12` race 3, `13` time trial, `14`–`16` sprint
shootout 1–3, `17` short sprint shootout, `18` one-shot sprint shootout, `100` sprint. Values of `formulaType` used
here: `0` F1 (modern), `2` F2, `7` F2 2021, `13` F1 2026.

**Sessions**

- `GET api/Sessions?pageIndex=0&pageSize=15` returns one page of the finished sessions, newest first, as
  `{ "items": [...], "totalCount": n }`. `pageIndex` defaults to `0` and must be at least `0`; `pageSize` defaults to
  `15` and must be between `1` and `100`. A page beyond the end has no items. Each item has `sessionDbId`,
  `gameVersionId`, `gameVersion` (name), `trackId`, `track` (name), `formulaType`, `sessionType`, `cars`,
  `aiDifficulty` and `weather` (at the start). The server keeps the list for up to 5 minutes, but reads it again from
  the next request on after a session finished, was removed as invalid or was deleted (also after a delete that
  failed); a failed read is not kept either, so the next request reads again (see *Limits and errors*).
- Session type `100` (sprint) never comes from the game: the server reports a race (`10`) as sprint when, among the
  finished sessions of the same track and game version, the one directly before it by database id is a sprint shootout
  (`14`–`18`), or a race 2 (`11`) has a higher database id with no other race between them by database id. The shootout
  of an earlier weekend therefore marks no later race that has another finished session in between. No other session
  type is relabelled, and the decision uses the stored types only. The list, `Session/{id}`, `SessionsOfTrack/{trackId}`
  and the championship assignment apply this one rule. No session endpoint returns the session code.
- `GET api/Sessions/Session/{id}` returns one session, finished or not, with the fields of a list item.
- `GET api/Sessions/SessionsOfTrack/{trackId}` returns all sessions of the track, finished or not, newest first, with the fields of a list item.
- `GET api/Sessions/SessionsCount` returns the number of finished sessions as a plain number.
- `GET api/Sessions/LastFinishedSession` returns the database id of the newest finished session that is not a
  Supercars session as a plain number, `0` when there is none.
- `GET api/Sessions/FastestLapOfSession/{sessionId}` returns the fastest completed lap of the session whose lap time is
  not implausible: `driverName`, `driverId`, `lapTime`, `lapTimeSector1`–`lapTimeSector3`, `lapNumber`, `carPosition`,
  `sessionId`, `lapId`, `participantId`. Without such a lap all values are empty or `0` (`lapId` is `0`).
- `GET api/Sessions/FastestLapsOfSession/{sessionId}` returns all such laps of the session, fastest first, with the
  same fields; `[]` when there are none.
- `GET api/Sessions/LoadSessionTimeTable/{sessionId}` returns `drivers`, one entry per participant (`participantId`,
  `arrayIndex`, `driverName`, `carNumber`, `nationality`, `teamName`), and `timeTable`, one entry per participant with a
  final classification (`dbId`, `participantDbId`, `arrayIndex`, `driverName`, `carNumber`, `teamName`, `nationality`,
  `startingPosition`, `finishPosition`, `lapsDriven`, `pitStops`, `numberOfPenalties`, `penaltiesTime`,
  `totalRaceTime` and `fastestLapTime` as `mm:ss.fff`), ordered by `finishPosition`. The response has no other
  fields.
- `DELETE api/Sessions/DeleteSession/{sessionId}/{sessionCode}` deletes a session (see *Deleting a session*) and
  returns `true` or `false`.

**Participants, final classification, telemetry, fastest laps, games**

- `GET api/Participants/ParticipantsOfSession/{sessionId}` returns the participants: `participantDbId`, `driverName`,
  `driverNationality`, `teamName`, `isHumanControlled`, `carRaceNumber`, `isMyTeam`; `[]` when there are none.
- `GET api/FinalClassification/{sessionId}` returns the final classification ordered by finish position: `dbId`,
  `participantDbId`, `arrayIndex`, `driverName`, `carNumber`, `teamName`, `nationality`, `startingPosition`,
  `finishPosition`, `lapsDriven`, `pitStops`, `numberOfPenalties`, `penaltiesTime`, and as text:
  - `totalRaceTime` as `mm:ss.fff`, or `h:mm:ss.fff` from one hour on;
  - `fastestLapTime` as `mm:ss.fff`, `-` without a lap time;
  - `raceTimeDifference` to the first entry: `0.000` for the first entry, `+ N lap(s)` for a car with fewer laps,
    otherwise `+s.fff` or, from one minute on, `+m:ss.fff`;
  - `fastestLapTimeDifference` to the best lap time of all entries in the same `+s.fff` / `+m:ss.fff` format, empty for
    the fastest entry; `isFastestSessionLapTime` is `true` for the entry with the best lap time.
- `GET api/CarTelemetry/HasUserTelemetry/{sessionId}` returns `true` when telemetry of a human-controlled participant
  is stored for the session.
- `GET api/CarTelemetry/TelemetryByLap/{lapId}` returns the telemetry samples of a lap in frame order, each with
  `packetId` (frame identifier), `distance` (lap distance, m), `speed`, `throttle`, `brake`, `gear` and `engineRPM`;
  `[]` when there are none.
- `GET api/CarTelemetry/TelemetryByParticipantFastestLap/{participantId}` returns the same samples for the fastest
  completed lap of the participant; `[]` when there are none.
- `GET api/FastestLap/FastestLapDataOfSession/{sessionId}` returns a summary over the completed laps of the session
  whose lap time is not implausible: the fastest lap with its driver and sector times, the fastest time of each sector
  with its driver, the theoretical best lap (sum of the fastest sectors), the fastest lap of a human player, the track's
  reference lap and sector times, and for every driver-related value whether the driver is human. Lap times are text
  `mm:ss.fff`, sector times `ss.fff`; the differences of the human player's lap and sectors to the reference
  (`referenceDifferenceHumanLapTime`, `referenceDifferenceHumanSector1Time`–`…Sector3Time`) are human time minus
  reference time as `+s.fff` / `-s.fff` (from one minute on `+m:ss.fff` / `-m:ss.fff`, `0.000` when equal). For an unknown session only `sessionId` is set.
- `GET api/FastestLap/FastestLap/{trackId}` returns the fastest laps ever driven on the track, over all game versions
  and all stored sessions: for F1 (formula F1 modern and F1 2026, reported as `formulaType` `0`) and for F2 (F2 and
  F2 2021, reported as `2`) the fastest lap in practice, qualifying and race sessions each (`lapSessionType` `0`, `1`,
  `2`), counting only completed laps that are neither declared invalid by the game nor implausible. Each entry has
  `trackId`, `gameVersionId`, `gameVersionName`, `driverId`, `driverName`, `formulaType`, `lapSessionType`, `lapTime`
  and `referenceTime` (the track's reference lap time), and `diffReference` (lap time minus reference time in
  milliseconds, negative when the lap is faster than the reference). A combination without such a lap has no entry; without a
  `trackId` the result is `[]`.
- `GET api/Games` returns the known game versions ordered by year: `id`, `gameVersion` (name), `gameVersionCode`
  (`major.minor`), `lastUsed` (date and time of last use, UTC, in the server's short format; `-` when unknown) and
  `sessions` (number of finished sessions).

## Limits and errors

- Paging parameters outside the limits of `GET api/Sessions` are rejected with `400 Bad Request` and the text
  `Invalid paging parameters. pageIndex must be >= 0 and pageSize must be between 1 and 100.`
- A route value that is not a number (or, for `sessionCode`, not an unsigned 64-bit number) is rejected with
  `400 Bad Request`.
- `GET api/Sessions/Session` without an id or with id `0` returns `404 Not Found`; an id that matches no session
  returns `204 No Content`.
- A session, track, lap or participant that does not exist is otherwise not an error: the endpoints return `[]`, an
  object with empty values, `0`, `false` or, for `GET api/Sessions/SessionsOfTrack/{trackId}` without sessions,
  `204 No Content`.
- A database error while reading is answered as follows:
  - `GET api/Sessions` returns an empty page;
  - `GET api/Sessions/LastFinishedSession` returns `0`;
  - `GET api/Sessions/SessionsOfTrack/{trackId}` returns `204 No Content`;
  - `GET api/Sessions/LoadSessionTimeTable/{sessionId}` returns empty `drivers` and `timeTable`;
  - `GET api/FinalClassification/{sessionId}` returns `[]`;
  - every other endpoint of this area returns `500 Internal Server Error`.
- A delete that does not match a session, or that fails, returns `200 OK` with `false`.
- The kept session list is one entry of at most 16 MiB of JSON (about 80,000 sessions at about 200 bytes each);
  a larger list is not kept, is logged as an error and is read on every request.

## Related decisions

- [0004: The session list is cached in HybridCache under a change counter](../decisions/0004-session-list-cache-keyed-by-a-change-counter.md)
- [0011: The session code of a stored session stays unpublished](../decisions/0011-the-session-code-stays-unpublished.md)
- [0012: Deleting a session empties its championship slots in one transaction](../decisions/0012-deleting-a-session-empties-its-championship-slots.md)
- [0013: One sprint race rule over the finished sessions for every session endpoint](../decisions/0013-one-sprint-race-rule-for-every-session-endpoint.md)
- [0014: The session time table drops the fields it never filled](../decisions/0014-time-table-drops-the-fields-it-never-filled.md)
- [0029: A sprint shootout marks only the race directly after it](../decisions/0029-a-sprint-shootout-marks-only-the-race-directly-after-it.md)

## Not here

- Database providers, connection variables, migrations and the general error behavior of database access:
  [Storage](storage.md).
- How packets are received and accepted, and how a session change is detected:
  [Telemetry ingestion](telemetry-ingestion.md).
- The data of the session that is running right now and its push to the clients: [Live session](live-session.md).
- The track list and learned track outlines: [Track shapes](track-shapes.md).
- Championships, the active championship of a session and statistics:
  [Championships and statistics](championships-statistics.md).
- Base route, caching, CORS and the absence of authentication: [Web API](web-api.md).
- How the web app presents sessions and asks for the session code when deleting: [Web app](web-app.md).
