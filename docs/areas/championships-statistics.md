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
- A championship counts as running while it is not marked finished. No endpoint marks a championship finished.

### Creating a championship

- `POST api/Championship/CreateChampionship` creates a championship from a JSON body with the fields
  `gameVersionId` (database id of the game version), `mode` (see above) and `tracks` (a list of track numbers, the
  numbering the game uses in its packets, e.g. `0` Melbourne, `27` Imola).
- The request needs a `gameVersionId` greater than `0` and at least **6** entries in `tracks`.
- The tracks are added in the order of the request. A track number no stored track has is skipped and logged as a
  warning; the championship is created with the remaining tracks.
- On success the answer is `200 OK` with the body `true`.

### Assigning a session

- A session is assigned to the track of the running championship of its game version that has the session's track.
  The session's type decides the slot:

  | Session type | Slot |
  | ------------ | ---- |
  | Qualifying 3, short qualifying, one-shot qualifying | qualifying |
  | Sprint shootout 3, short sprint shootout, one-shot sprint shootout | sprint shootout |
  | Sprint | sprint |
  | Race 2, and Race unless it counts as a sprint | race |

- A Race session counts as a sprint when the same game version has a sprint shootout session (any sprint shootout
  type) at the same track that was stored before it.
- Assigning a session to a slot replaces the session the slot held before.
- `POST api/Championship/AddToChampionship/{sessionId}` assigns the session with that database id; it has no body.
  On success the answer is `200 OK` with an empty body.

### Reading championships

- `GET api/Championship` returns every championship, ordered by the database id of the game version. Each entry has
  `championshipId`, `gameVersionId`, `gameVersionName`, `gameVersionYear`, `number` (the season) and `tracks`;
  `tracks` is `null` for a championship without tracks.
- The tracks are listed in the order they were added. Each track has `championshipTrackId` (the database id of the
  track, the id `GET api/Tracks/Track/{id}` expects, see [Track shapes](track-shapes.md)) and the player's result per
  slot: `qualifyingPosition`, `sprintQualifyingPosition` (the sprint shootout), `sprintPosition` and `racePosition`.
- A result is the finish position of the human-controlled participant in the final classification of the session in
  that slot; when a session has several human-controlled participants, the one stored first counts. A result is `0`
  when the slot is empty or the session has no such classification entry.
- `racePoints` and `sprintPoints` are derived from the race and sprint result:

  | Position | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | other |
  | -------- | - | - | - | - | - | - | - | - | - | -- | ----- |
  | Race points | 25 | 18 | 15 | 12 | 10 | 8 | 6 | 4 | 2 | 1 | 0 |
  | Sprint points | 8 | 7 | 6 | 5 | 4 | 3 | 2 | 1 | 0 | 0 | 0 |

- `GET api/Championship/IsActiveChampionship/{sessionId}` returns the id of the running championship the session can
  be assigned to, or `0`. A championship is returned only when the session exists, its formula is F1 (the modern
  formula, value `0`), its stored session type is one of the types in the slot table above, and the running
  championship of its game version contains the session's track.
- `GET api/Championship/IsSessionInChampionshipActive/{championshipId}/{sessionId}` returns `true` when the session
  is the one held by the slot its type belongs to (by the rule above) on its track in that championship, otherwise
  `false`.

### Server statistics

- `GET api/Statistics` returns the packet counters of the running service. They are kept in memory only: they start
  at `0` when the service starts and are not stored.
- A statistics session is a session of the game as identified by the session id in the packet headers. When a packet
  of another session is processed, the counters of the current session become the counters of the last session and
  the current session counters start at `0` (see [Telemetry ingestion](telemetry-ingestion.md) for how packets are
  assigned to sessions). This happens only when a session was current before.
- The answer has these fields; times are milliseconds, an average is `0` while its count is `0`:

  | Field | Meaning |
  | ----- | ------- |
  | `currentSessionId`, `lastSessionId` | session id of the game (unsigned 64-bit number), `0` when there is none |
  | `currentSessionGameVersion`, `lastSessionGameVersion` | game version from the packet header, e.g. `2025` |
  | `packetsReceivedTotal` | packets received over UDP and from the replay port since the start |
  | `packetsReceivedCurrentSession`, `packetsReceivedLastSession` | packets received for the current and the last session |
  | `packetsInQueue`, `packetsInProcessorQueue` | packets waiting to be processed, at the time of the last update |
  | `totalPacketsProcessed`, `totalPacketProcessingTime`, `averagePacketProcessingTime` | processed packets and their processing time |
  | `totalPacketsLogged`, `totalPacketLogTime`, `averagePacketLogTime` | packets written by the raw packet logging and the time it took |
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
  GameVersionId must be greater than 0 and at least 6 tracks are required.` when `tracks` is missing, has fewer than
  6 entries or `gameVersionId` is not greater than `0`. A body that is not such a JSON object is rejected with
  `400 Bad Request` before it is evaluated. When the championship cannot be stored, the answer is
  `500 Internal Server Error` with the body `false`.
- The minimum of 6 tracks is checked on the request; skipped unknown track numbers can leave a championship with
  fewer tracks.
- `POST api/Championship/AddToChampionship/{sessionId}` answers:
  - `400 Bad Request` with the text `Invalid session` when the id is not greater than `0` or no session has it;
  - `404 Not Found` with the text `Track is not part of the championship!` when there is no running championship for
    the session's game version, its track is not part of it, or the session's type has no slot;
  - `404 Not Found` with the text `Session not added to championship!` when the assignment could not be stored.
- `IsActiveChampionship` answers `0` and `IsSessionInChampionshipActive` answers `false` for an unknown session; both
  answer `200 OK` in that case.
- `GET api/Statistics` always answers `200 OK`.
- Every championship and statistics endpoint is reachable without authentication; see [Web API](web-api.md).

## Related decisions

None recorded yet.

## Not here

- The sessions themselves, their final classification and how a session's type is reported:
  [Sessions](sessions.md).
- The track list and `GET api/Tracks/Track/{id}`: [Track shapes](track-shapes.md).
- How packets are received, which are accepted and when a new session starts: [Telemetry ingestion](telemetry-ingestion.md).
- The OpenTelemetry metrics of the packet pipeline: [Observability](observability.md).
- The pages that show championships and statistics: [Web app](web-app.md).
- Routing, caching and the absence of authentication for all endpoints: [Web API](web-api.md).
