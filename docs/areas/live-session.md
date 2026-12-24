# Live session

## Scope

What the server pushes and serves about the session that is currently being received: the `/live` SignalR hub, the
once-per-second live session state and data, and the live car positions for the track map. The web app's live view
relies on it, and so does any other client that connects to the hub; the behavior of the live view in the web app is
described here as well.

## Behavior

### The `/live` hub

- The SignalR hub is reachable at the path `/live` and uses JSON messages with camel-case field names.
- A web page of an origin that is not allowed connects only with the token of a negotiation; see
  [Cross-origin access](web-api.md#cross-origin-access).
- A client can invoke two hub methods, both without arguments:
  - `SubscribeLivePositions` registers the connection as a subscriber of the live positions,
    and then sends the current snapshot to the calling connection only, when there is one.
  - `UnsubscribeLivePositions` stops the sends of the live positions to the connection.
- The server sends three messages to clients:

  | Message | Recipients | Arguments |
  | ------- | ---------- | --------- |
  | `IsLiveSession` | every connected client | `isLiveSession` (boolean), `liveSessionId` (number) |
  | `LiveSessionDataUpdated` | every connected client | the live session data (see below) |
  | `LivePositionsUpdated` | the subscribed connections, and the subscribing client once | one live positions snapshot, or `null` once after it was cleared (see below) |

- A subscription belongs to a connection, which is forgotten when it closes. A client that reconnects gets a new connection and has to call
  `SubscribeLivePositions` again.

### Live session state and polling

- `GET api/LiveSession` starts the server's live session polling and answers `200 OK` with an empty body. Only the
  first request starts it; later requests change nothing. Once started, the polling runs until the server stops.
- The polling ticks once per second, the first tick one second after it was started. On every tick the server sends
  `IsLiveSession` to every connected client, so a client that connects later receives the current state within a
  second. When live session data exists, the same tick also sends `LiveSessionDataUpdated` with the current data.
- `isLiveSession` is `true` from the first Session packet of a new session that the server records until that
  session ends or is recognized as invalid, and `false` otherwise (see [Sessions](sessions.md) for which sessions are
  recorded and when a session ends, and [Telemetry ingestion](telemetry-ingestion.md#session-change-detection) for
  when it is invalid).
- `liveSessionId` is the database id of the live session once it is stored, and `0` from the start of a new session
  until then. It keeps its value after the session ended, until the next session starts.
- The live session data is cleared together with `liveSessionId` when a new session starts and when a session is
  recognized as invalid, also while its removal still fails: `GET api/LiveSessionData` then answers default values and
  no `LiveSessionDataUpdated` is sent until the data of the next session exists. After a session ended its data stays until the next session starts.
- A failure to send a message is logged and does not stop the polling.

### Live session data

- `GET api/LiveSessionData` returns the current live session data, and `LiveSessionDataUpdated` carries the same
  fields: `dbId`, `sessionGameId`, `isFinished`, `currentCarsOnTrack`, `sessionType`, `sessionDuration`,
  `sessionTimeLeft`, `airTemperature`, `trackTemperature`, `isSafetyCar`, `weather`, `fastestSector1`,
  `fastestSector1Driver`, `fastestSector2`, `fastestSector2Driver`, `fastestSector3`, `fastestSector3Driver`,
  `fastestLap`, `fastestLapDriver`, `drivers` and `timeTable`.
- Every entry of `drivers` has `arrayIndex`, `driverName`, `carNumber`, `gridPosition`, `carPosition`, `nationality`,
  `teamName`, `currentDriverStatus`, `currentLapTime`, `fastestSector1`, `fastestSector2`, `fastestSector3`,
  `fastestLapTime`, `lapsDriven` and `currentUsedTyre`.
- Lap and sector times (`currentLapTime`, `fastestSector1`-`3`, `fastestLap`, `fastestLapTime`) are milliseconds; from
  F1 2023 on a sector time includes the whole-minute part the game sends separately.
- `timeTable` lists the `arrayIndex` of the drivers in their current running order.
- Enumerations (`sessionType`, `weather`, `currentDriverStatus`, `currentUsedTyre`) are sent as numbers.

### Live positions

- The server creates live positions snapshots from the Motion packets of a session it records, while that session is
  not finished. Motion packets are only evaluated from F1 2021 on, so older games have no live positions.
- A new snapshot is created for the first Motion packet of a session, whenever at least 0.09 s of session time
  (0.1 s with a tolerance of 0.01 s) passed since the last snapshot, and immediately when the session time went back,
  as after a flashback. While the session time does not advance, for example while the game is paused, no snapshot
  is created. The throttling follows the session time of the packets, not the clock of the server.
- The server checks for a new snapshot every **100 ms** and sends each snapshot at most once as
  `LivePositionsUpdated` to each subscribed connection separately, with at most one send pending per connection. When several snapshots were
  created between two checks, only the latest one is sent. A connection whose previous send is still pending (a client
  that does not read) skips the snapshots until that send completes and then receives the latest one; it delays no
  other connection ([decision 0024](../decisions/0024-live-positions-are-sent-per-connection.md)). A failure to send is
  logged once; the next snapshot is sent as usual.
- When the snapshot is cleared (a session ended or started, or was recognized as invalid), the server sends
  `LivePositionsUpdated` once with `null` instead of a snapshot; it sends nothing while it never had a snapshot.
- When a client subscribes, the server sends it the current snapshot at once, so a client joining while the session time
  stands still, for example during a pause, draws the cars without waiting. Nothing is sent when there is no snapshot.
  The client may receive the same snapshot twice, once on subscribe and once from the broadcast; the order of the two
  is not guaranteed ([decision 0023](../decisions/0023-a-subscribing-client-receives-the-current-snapshot.md)).
- A snapshot has `sessionDbId`, `trackDbId` (the database id of the track, `0` when the track is unknown),
  `gameVersionDbId` (the database id of the game version), `sessionTime` (seconds), `frameIdentifier` and `cars`.
  `trackDbId` and `gameVersionDbId` are the ids to request the learned outline with (see
  [Track shapes](track-shapes.md)).
- `cars` holds one entry per car with participant data, ordered by `arrayIndex`. Cars whose X or Z coordinate is not a
  finite number are left out. Each entry has `arrayIndex`, `driverName` and `teamName` (empty when unknown),
  `carNumber`, `carPosition` (position in the session, `0` when unknown), `driverStatus`, `isPlayer` (the car of the
  player of the sending game), and `positionX` and `positionZ`, the world coordinates of the game in meters on the
  ground plane.
- `driverStatus` is a number: `0` unknown, `1` in garage, `2` flying lap, `3` in lap, `4` out lap, `5` on track.
- The current snapshot is cleared when a new session starts, when a session ends and when a session is recognized as
  invalid, also while its removal still fails. The next snapshot is sent once the next recorded session produces one.

### Live view in the web app

- When the web app starts, it connects to the hub at `live` below its base URL with automatic reconnect, listens for
  `IsLiveSession` and sends `GET api/LiveSession` once, so the polling runs as soon as any browser opened the app. A
  failed first connection attempt is repeated on the same connection after 5 seconds and then every 15 seconds until
  it succeeds; automatic reconnect covers only a connection lost after it was established.
- The navigation shows a live indicator: it is active and links to the live view (`/livesession`) only while the hub
  connection is established and `isLiveSession` is `true`. While the connection is down, it shows that the live status
  is unavailable.
- The live view loads `GET api/LiveSessionData` once when it opens and afterwards takes every
  `LiveSessionDataUpdated`. It shows the session headline, weather, temperatures, fastest lap and remaining session
  time, and a time table in the order of `timeTable`, numbered from 1. It loads the session details
  (`GET api/Sessions/Session/{id}`) once when `dbId` changes to another session and once when the session becomes
  finished.
- When `IsLiveSession` reports `liveSessionId` `0` while the live view shows a stored session (the server clears
  the id and the data together, for example when it recognizes a session as invalid), the view clears everything it
  shows, as when it opens: headline, weather, temperatures, fastest lap, remaining time, time table and highlight. A
  session-details answer still pending is dropped, and the next session shows once its data arrives. See
  [decision 0027](../decisions/0027-the-live-view-resets-on-live-session-id-0.md).
- The track map on the live view receives the live positions only while it is shown: the app subscribes
  when the first component needs the positions and the connection is established, unsubscribes when the
  last one is gone, and subscribes again after every automatic reconnect. Positions that arrive while no component
  needs them are dropped.
- The track map requests the outline with `GET api/Tracks/Track/{trackDbId}/Shape/{gameVersionDbId}` for the track
  and game version named in the snapshot, as soon as a snapshot with a `trackDbId` greater than `0` arrives and again
  whenever the track or game version changes; a change removes the previous outline first.
- An outline answered with `404 Not Found`, or one with fewer than 3 points, counts as not learned yet: the map says
  that the outline is learned during the first laps of the session. Any other error shows that the map could not be
  loaded. In both cases the outline is requested again with the first snapshot that arrives at least **30 seconds**
  after the previous request; there is no timer, so while no snapshot arrives the outline is not requested again. The
  shown text stays unchanged while that repeated request is pending.
- A `null` message removes all cars, the legend and the outline from the map and shows the waiting text; an outline
  request still pending is dropped, so its late answer changes nothing. The next snapshot requests the outline again,
  also for the same track and game version.
- The map draws the outline closed, with a start/finish line at its first point, using the world X and Z coordinates
  unchanged (Z is not inverted, which would mirror the track). Every car is a dot in its team color, labelled with
  its car number when it is known; a dot moves to its new position within 100 ms. The player's car is drawn above
  the others.
- Cars with the driver status in garage are not drawn on the map; the legend still lists them, marked as in the
  garage. The legend orders the cars by `carPosition`; cars without a position follow, ordered by `arrayIndex`.
- Hovering a row of the time table or an entry of the legend highlights that car on the map: it is drawn larger and
  ringed, and the other cars are dimmed. A hovered legend entry takes precedence over a hovered row. A legend entry is also highlighted while it has keyboard
  focus; the entries are reachable with Tab.

## Limits and errors

- The hub and the live endpoints accept every client without authentication, except that the hub refuses a web page of
  an unlisted origin without a connection token; see [Web API](web-api.md#cross-origin-access).
- `GET api/LiveSessionData` answers `200 OK` with default values (`dbId` `0`, empty `drivers` and `timeTable`) while
  no live session data exists.
- No live positions are produced for games before F1 2021, for sessions the server does not record and after a
  session is finished. A client receives the current snapshot once when it subscribes and then the ones sent after it subscribed.
- Failures to send hub messages are logged on the server; neither the polling nor the position broadcasts stop
  because of them.
- If the web app cannot load the live session data or the session details, it shows an error notification.

## Related decisions

- [0005: A cleared live positions snapshot is sent as null](../decisions/0005-cleared-live-positions-are-sent-as-null.md)
- [0024: Live positions are sent per connection](../decisions/0024-live-positions-are-sent-per-connection.md)
- [0023: A subscribing client receives the current snapshot](../decisions/0023-a-subscribing-client-receives-the-current-snapshot.md)
- [0027: The live view resets when the live session id is 0](../decisions/0027-the-live-view-resets-on-live-session-id-0.md)

## Not here

- How outlines are learned and stored, and the track and shape endpoints: [Track shapes](track-shapes.md).
- Which packets are accepted and which are evaluated per game version: [Telemetry ingestion](telemetry-ingestion.md).
- Which sessions are recorded, when a session counts as finished, and the session endpoints:
  [Sessions](sessions.md).
- General hub and HTTP rules (base route, CORS, caching, no authentication): [Web API](web-api.md).
- How `/live` and `/api` reach the service through the web app's nginx proxy: [Deployment](deployment.md).
- The other pages, the navigation in general and the demo build, which replays recorded hub messages:
  [Web app](web-app.md).
