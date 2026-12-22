# Championships and statistics

## Scope

Championships group the sessions a player drives in one season of a game into a table of tracks with the player's
results and points; this area covers creating a championship, assigning a session to it and the endpoints that read
championships. It also covers the server statistics: the packet counters and processing times of the running
service. The web app's Championships, Sessions and Server Statistics pages rely on these endpoints (see
[Web app](web-app.md)).

## Behavior

### Championships

- A championship belongs to one game version and one mode, and holds a season number and a list of tracks. The modes
  are `0` Career, `1` My team and `2` Solo championship.
- The season number of a new championship is the number of championships already stored for the same game version
  and mode, plus 1; the first season is `1`.
- Every track of a championship has four slots, each holding at most one session: qualifying, sprint shootout,
  sprint and race.
- A running championship is one that is not marked finished. When several championships of a game version are
  running, the one with the highest id is the running one: it receives the sessions and is the one
  `IsActiveChampionship` returns (record 0015). The server has no action that marks a championship finished.

### Creating a championship

- `POST api/Championship/CreateChampionship` creates a championship from a JSON body with the fields
  `gameVersionId` (database id of the game version), `mode` (see above) and `tracks` (a list of track numbers, the
  numbering the game uses in its packets, e.g. `0` Melbourne, `27` Imola, `42` Madrid).
- The request is accepted only when `gameVersionId` names a stored game version, `mode` is `0`, `1` or `2`, and
  `tracks` holds **6 to 64** entries, each a different number that names a stored track. A rejected request stores
  nothing. The check stops at the first unknown track number and logs only that one.
- The tracks are stored in the order of the request.
- The championship and all its tracks are written in one transaction: when a write fails nothing is kept.
- On success the answer is `200 OK` with the body `true`.

### Assigning a session

- A session is assigned to the session's track in a running championship of its game version. The session's type
  decides the slot:

  | Session type | Slot |
  | ------------ | ---- |
  | Qualifying 3, short qualifying, one-shot qualifying | qualifying |
  | Sprint shootout 3, short sprint shootout, one-shot sprint shootout | sprint shootout |

- A session is assigned only when it was driven with F1 cars (formula `0`, F1 modern, or `13`, F1 26) and its type
  belongs to one of the slots; `IsActiveChampionship` applies the same rule.
- A race session is assigned to the race slot, a sprint race to the sprint slot; whether a race is a sprint race is
  decided by the sprint rule of the session endpoints (see [Sessions](sessions.md)), not restated here.
- When a race 2 is assigned and the race slot of the track holds a race that the sprint rule, with that race 2 now
  among the finished sessions, labels a sprint race, that race moves to the sprint slot and the race 2 takes the race
  slot, in the same write.
- Assigning a session to a slot replaces the session the slot held before.
- A session assigned to the race or the sprint slot is removed from the other of these two slots in the same write,
  when that slot holds it. A race stored in the wrong one of them is therefore corrected by assigning it again, but
  only in the championship that currently receives sessions (record 0015); older championships keep their slots.
- When a session is deleted, every slot that held it is emptied (see [Sessions](sessions.md)); the other slots keep
  their sessions.
- `POST api/Championship/AddToChampionship/{sessionId}` assigns the session with that database id; it has no body.
  On success the answer is `200 OK` with an empty body.

### Reading championships

- `GET api/Championship` returns every championship, ordered by the database id of the game version and then by the
  championship id. Each entry has `championshipId`, `gameVersionId`, `gameVersionName`, `gameVersionYear`, `number`
  (the season), `mode` (`0`, `1` or `2`, as a number) and `tracks`, which is `[]` for a championship without tracks.
- The tracks are listed in the order they were added. Each track has `championshipTrackId` (the database id of the
  track, the id `GET api/Tracks/Track/{id}` expects, see [Track shapes](track-shapes.md)) and the player's result per
  slot: `qualifyingPosition`, `sprintQualifyingPosition` (the sprint shootout), `sprintPosition` and `racePosition`.
- `qualifyingDifficulty`, `sprintQualifyingDifficulty`, `sprintDifficulty` and `raceDifficulty` hold the stored AI
  difficulty of the session in that slot, `0` for an empty slot (record 0016).
- A result is the finish position of the human-controlled participant in the final classification of the session in
  that slot; when a session has several human-controlled participants, the one stored first counts. A result is `0`
  when the slot is empty or the session has no such classification entry.
- `racePoints` and `sprintPoints` are derived from the race and sprint result:

  | Position | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | other |
  | -------- | - | - | - | - | - | - | - | - | - | -- | ----- |
  | Race points | 25 | 18 | 15 | 12 | 10 | 8 | 6 | 4 | 2 | 1 | 0 |
  | Sprint points | 8 | 7 | 6 | 5 | 4 | 3 | 2 | 1 | 0 | 0 | 0 |

- `GET api/Championship/IsActiveChampionship/{sessionId}` returns the id of a running championship the session can
  be assigned to, or `0`. A championship is returned only when the session exists, it is eligible (see *Assigning a
  session*), and the running championship of the session's game version contains the session's track.
- `GET api/Championship/IsSessionInChampionshipActive/{championshipId}/{sessionId}` returns `true` when the session
  is the one held by the slot its type belongs to on its track in that championship, otherwise `false`.

### Server statistics

- `GET api/Statistics` returns the packet counters of the running service. They are kept in memory only: they start
  at `0` when the service starts and are not stored.
- A statistics session is a session of the game as identified by the session id in the packet headers. When a packet
  of another session is processed, the counters of the current session become the counters of the last session and
  the current session counters start at `0` (see [Telemetry ingestion](telemetry-ingestion.md) for how packets are
  assigned to sessions). This happens only when a session was current before. The statistics' session
  changes only on a packet of a supported game version.
- The answer has these fields; times are milliseconds, an average is `0` while its count is `0`:

  | Field | Meaning |
  | ----- | ------- |
  | `currentSessionId`, `lastSessionId` | session id of the game (unsigned 64-bit number), `0` when there is none |
  | `currentSessionGameVersion`, `lastSessionGameVersion` | game version from the packet header, e.g. `2025` |
  | `packetsReceivedTotal` | packets received over UDP and from the replay port since the start |
  | `packetsReceivedCurrentSession`, `packetsReceivedLastSession` | packets received for the current and the last session |
  | `packetsInQueue`, `packetsInProcessorQueue` | packets waiting to be processed, at the time of the last update |
  | `totalPacketsProcessed`, `totalPacketProcessingTime`, `averagePacketProcessingTime` | processed packets, processing time |
  | `totalPacketsLogged`, `totalPacketLogTime`, `averagePacketLogTime` | packets written by raw packet logging, its time |
  | `currentSessionMetrics`, `lastSessionMetrics` | counters per packet type of the current and the last session |

- The per-session counters have one object per packet type — `motion`, `session`, `lapData`, `event`,
  `participants`, `carSetups`, `carTelemetry`, `carStatus`, `finalClassification`, `lobbyInfo`, `carDamage`,
  `sessionHistory`, `tyreSets`, `motionEx`, `timeTrial`, `lapPositions`, `carTelemetry2` and `unknown` (any other
  type) — each with `received`, `totalProcessingTime` and `avgProcessingTime`. They also have `totalPacketsReceived`
  (the sum over all types), `unsuccessfullyProcessed` (packets whose processing failed) and `errors` (failed packets
  that reported an error message).
- Packets are counted as logged only while raw packet logging is active (see
  [Telemetry ingestion](telemetry-ingestion.md)).

## Limits and errors

- `POST api/Championship/CreateChampionship` answers `400 Bad Request` with the text `Invalid championship data.
  GameVersionId must name a stored game version, mode must be 0, 1 or 2, and tracks must hold 6 to 64 different known
  track numbers.` when `tracks` is missing, `gameVersionId` is not greater than `0` or names no stored game version,
  `mode` is not `0`, `1` or `2`, `tracks` has fewer than 6 or more than 64 entries, a number appears twice or a number
  names no stored track. A body that is not such a JSON object is rejected with
  `400 Bad Request` before it is evaluated. When the championship cannot be stored, the answer is
  `500 Internal Server Error` with the body `false`.
- `POST api/Championship/AddToChampionship/{sessionId}` answers:
  - `403 Forbidden`, and nothing is stored, when the [cross-origin rules](web-api.md#cross-origin-access) refuse the
    request;
  - `400 Bad Request` with the text `Invalid session` when the id is not greater than `0` or no session has it;
  - `400 Bad Request` with the text `Only qualifying, sprint shootout, sprint and race sessions of F1 cars can be
    added to a championship!` when the session's formula or type cannot be assigned; nothing is stored;
  - `404 Not Found` with the text `No running championship for the game version of the session!` when no championship
    of the session's game version is running;
  - `404 Not Found` with the text `Track is not part of the championship!` when the session's track is not part of
    the running championship of its game version;
  - `404 Not Found` with the text `Session not added to championship!` when the assignment could not be stored.
- `IsActiveChampionship` answers `0` and `IsSessionInChampionshipActive` answers `false` for an unknown session; both
  answer `200 OK` in that case.
- `GET api/Statistics` always answers `200 OK`.
- Every championship and statistics endpoint is reachable without authentication; see [Web API](web-api.md).

## Related decisions

- [0013: One sprint race rule for every session endpoint](../decisions/0013-one-sprint-race-rule-for-every-session-endpoint.md)
- [0015: The newest running championship of a game version receives its sessions](../decisions/0015-the-newest-running-championship-receives-sessions.md)
- [0016: A championship track's difficulty is the AI difficulty of the session in each slot](../decisions/0016-championship-difficulty-is-the-sessions-ai-difficulty.md)

## Not here

- The sessions themselves, their final classification and how a session's type is reported:
  [Sessions](sessions.md).
- The track list and `GET api/Tracks/Track/{id}`: [Track shapes](track-shapes.md).
- How packets are received, which are accepted and when a new session starts:
  [Telemetry ingestion](telemetry-ingestion.md).
- The OpenTelemetry metrics of the packet pipeline: [Observability](observability.md).
- The pages that show championships and statistics: [Web app](web-app.md).
- Routing, caching and the absence of authentication for all endpoints: [Web API](web-api.md).
