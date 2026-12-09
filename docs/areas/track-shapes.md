# Track shapes

## Scope

The list of known tracks and the track outlines the server learns from the cars driving on them, because neither EA
nor the telemetry provides a track map. The web app relies on the outlines for the live track map and the tracks page;
API clients rely on the track and shape endpoints described here (implemented in `F1Server.Service/Tracks`).

## Behavior

### Track list

- The tracks are a fixed list that ships with the database schema; the server never adds, changes or removes a track
  while it runs. Every track has a database id, the game's track number and a name.
- A track in the telemetry is identified by its game track number. A track number that is not in the list has no
  track: no shape is learned for it and live data names no track for it.

### Learning a shape

- A shape is learned only for games from F1 2021 on, only while a session is being recorded and not yet finished (see
  [Sessions](sessions.md)), and only when the session names a known track with a track length greater than 0 m.
- Whether a shape is needed is checked once per session, when the track of the session is first known. If a shape for
  this track and game version already exists, the session learns nothing.
- A learned position is the world position (X, Y, Z) of a car from the Motion packet together with its lap distance
  from the LapData packet **of the same frame** (the same frame identifier). A Motion and a LapData packet of different
  frames are never combined, and every frame is used at most once.
- All cars of the session contribute positions, not only the player's car. A car contributes only while it is active,
  outside the pit lane and in the driver status flying lap, in lap, out lap or on track, so the pit lane and the garage
  never become part of the outline.
- A position is discarded when its lap distance is negative or not less than the track length, or when one of its
  coordinates is not a finite number.
- Learning lasts at most until the session ends. A shape that is not complete by then is discarded; the next recorded
  session on the same track and game version starts over.

### Building the outline

- The lap is divided into segments of **5 m** of lap distance, starting at the start/finish line (lap distance 0).
  The number of segments is the track length divided by 5, rounded up; a lap distance in the last, shorter stretch
  belongs to the last segment.
- A segment keeps at most **32** positions; further positions for a full segment are ignored.
- Every segment with at least one position yields one anchor: the median of the lap distances and the median of each
  coordinate of its positions, taken separately, so a single spin or a different racing line does not move it.
- The outline has exactly one point per segment, at the lap distances 0 m, 5 m, 10 m and so on. Each point is
  interpolated linearly between the nearest anchors before and after its lap distance. The outline is closed: before
  the first anchor and after the last one, the interpolation continues across the start/finish line.
- The points are then smoothed with a moving average over **5 points** (the point and the two neighbours on each side,
  wrapping around the start/finish line), separately for X, Y and Z. The lap distance of a point is not changed.

### When a shape is stored

- The shape is **complete** when no run of more than **10** consecutive segments without a position exists anywhere
  around the closed lap, so a stretch of up to 50 m without a position is filled by interpolation.
- A complete shape is stored the first time afterwards that any contributing car crosses the start/finish line, i.e.
  its lap distance drops by more than half the track length between two of its frames while it stays on the race
  track. A car that leaves the race track, for example into the pit lane, does not count as crossing the line.
- A session stores at most one shape attempt: after the attempt, successful or not, the session learns nothing more.

### Storage per track and game version

- At most one shape exists per track and game version (game year). Shapes of different game versions of the same
  track are kept side by side, because the world coordinates of a track can change between game releases.
- A stored shape is never replaced, changed or deleted by the server; a later session never learns a second shape for
  the same track and game version. Deleting a session does not delete a shape.
- With every shape the server stores the track length (m), the point spacing (5 m), the number of positions used and
  the creation time in UTC, together with its points.

### Endpoints

All responses are JSON with camel-case field names. `trackId` is the database id of a track (`trackId` in the track
list), not the game's track number; `gameVersionId` is the database id of a game version.

- `GET api/Tracks` returns all tracks ordered by `trackId`. Each entry has `trackId`, `trackNumber` (the game's
  track number), `trackName`, `hasSession` (at least one stored session on this track), `sessions` (number of stored
  sessions on this track) and `referenceLapTime` (the track's reference lap time as `mm:ss.fff`).
- `GET api/Tracks/Track/{trackId}` returns `trackId`, `trackNumber` and `trackName` of one track.
- `GET api/Tracks/Track/{trackId}/Shape/{gameVersionId}` returns the shape of the track for exactly that game version.
- `GET api/Tracks/Track/{trackId}/Shape` returns the shape of the track for the newest game (the highest game year)
  for which a shape of this track exists.
- A shape is returned as an array of points ordered by `pointIndex`, one point every 5 m. Each point has `pointIndex`
  (0 at the start/finish line), `lapDistance` (m), and `positionX`, `positionY`, `positionZ`, the world coordinates of
  the game in meters, where X and Z span the ground plane and Y is the height.

## Limits and errors

- `GET api/Tracks/Track/{trackId}/Shape` and `GET api/Tracks/Track/{trackId}/Shape/{gameVersionId}` answer
  `404 Not Found` when no shape exists for the track (and game version), including an unknown `trackId` or
  `gameVersionId`. A shape that is still being learned is not visible.
- `GET api/Tracks/Track/{trackId}` answers `204 No Content` for an unknown `trackId`.
- No shape is learned for games before F1 2021, for unknown track numbers, for a track length of 0 m or less, for
  sessions that are not recorded, and for a session that ends before the shape is complete.
- When storing a shape fails, the server logs it and does not retry within the session; the shape is learned again
  in the next recorded session on that track and game version.

## Related decisions

None recorded yet.

## Not here

- How the live track map draws the outline and the cars on it, and when it requests the outline:
  [Live session](live-session.md).
- How the tracks page presents tracks and their outlines: [Web app](web-app.md).
- Which packets are accepted and that Motion packets are only evaluated from F1 2021 on:
  [Telemetry ingestion](telemetry-ingestion.md).
- When a session is recorded and when it counts as finished: [Sessions](sessions.md).
- The database providers and migrations that hold the shapes: [Storage](storage.md).
- General HTTP rules (base route, caching, CORS, no authentication): [Web API](web-api.md).
