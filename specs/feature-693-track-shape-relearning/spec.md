# Spec: Track shapes are stored on more evidence and can be relearned

Source: Issue #693
Status: Approved by Product Manager

## Problem

The server learns one track outline per track and game version from the cars' positions
([Track shapes](../../docs/areas/track-shapes.md)) and shows it on the live track map and the tracks page. Today the
outline is stored at the first start/finish crossing after the lap has no gap longer than 50 m, which can be well
within the first lap of one car, so most of the outline may be interpolated from few positions. A car on its in-lap
that turns into the pit entry still counts as on the race track until it crosses the pit lane line, so the pit entry
road can become part of the outline. A segment keeps the first 32 positions it gets, so a car standing or crawling off
the line fills it within about half a second and later correct passes are ignored. Once stored, an outline is never
replaced, and the operator can only get rid of a bad one by deleting database rows by hand. One bad lap thus becomes
the permanent outline of a track for a game year.

The issue's descriptions of the code were checked against it and hold (storing in the recorder's start-line check,
the pit status rule, the full-segment rejection, the early return when a shape exists). Its measurements on the
Austria recording (78.9 s, 497 of 865 segments, car 11 beside the line) were not repeated; no criterion rests on them.

## Scenarios

- S1: Given a recorded session on a track and game version without a shape, when one car drives one complete lap and
  the lap has no gap longer than 50 m, then no shape is stored yet and learning goes on.
- S2: Given the same session, when at least 90 % of the 5 m segments hold a position, no gap is longer than 50 m and
  the cars have completed at least 2 laps in total (one car twice, or two cars once each), then the shape is stored at
  the first start/finish crossing of any car on the race track at which all three hold, whether or not that crossing
  itself counts a lap (E1).
- S3: Given a car on its in-lap (driver status in lap), when it drives towards and into the pit entry, then none of
  its positions become part of the outline.
- S4: Given a car that stands or crawls (a spin, the gravel), when it sends positions less than 0.5 m away from its
  last accepted position, then those positions are ignored. Only a position the outline takes over becomes the car's
  last accepted position; a crawling car is thinned, not excluded (at 60 Hz any car slower than about 30 m/s loses
  some frames).
- S5: Given a segment that already holds 32 positions, when a new position for it arrives, then the oldest of the 32
  is replaced by the new one, so later laps can outvote an early outlier.
- S6: Given a stored shape, when an operator sends `DELETE api/Tracks/Track/{trackId}/Shape/{gameVersionId}`, then
  the answer is `204 No Content`, the shape with all its points is gone and
  `GET api/Tracks/Track/{trackId}/Shape/{gameVersionId}` answers `404 Not Found`.
- S7: Given a deleted shape, when the next recorded session on that track and game version starts, then it learns the
  outline again under the rules of S1 to S5 and stores it.

## Errors and edge cases

- E1: A crossing counts as a completed lap only when the same car's previous crossing was seen while it stayed on the
  race track — active, outside the pit lane and in driver status flying lap, in lap, out lap or on track, as today;
  the in-lap rule of S3 decides only which positions reach the outline, not whether a car is followed. The first crossing after the car joined the recording, left the pit lane or returned to the race track
  counts nothing. A flying lap that ends in an in-lap counts: the car's crossing is followed although its in-lap
  positions are not used.
- E2: A flashback that takes a car back across the start/finish line, followed by its crossing the line again, counts
  no extra completed lap.
- E3: Two different cars standing at the same spot are judged separately; each contributes its own first position.
- E4: `DELETE` for a track and game version without a shape, including an unknown `trackId` or `gameVersionId`,
  answers `404 Not Found`; a repeated delete of the same shape answers `404 Not Found` the second time. Whether a shape existed is decided by
  what the delete itself removed, not by a check before it, so of two concurrent deletes of one shape exactly one
  answers `204 No Content`.
- E5: A delete that fails in the database answers `500 Internal Server Error` without a body of its own, so with the problem-details body every such answer
  gets ([Web API](../../docs/areas/web-api.md)); the shape stays, and the failure is
  logged and counted as every failed database write ([Storage](../../docs/areas/storage.md)).
- E6: A delete while a session on that track and game version is running, which found the shape at its start, does
  not make that session learn; the next recorded session does. A live map already showing the outline keeps it until
  the track or game version changes or the page is reloaded (the web app is unchanged).
- E7: A session that ends before S2's conditions hold stores nothing; the next recorded session starts over, as today.
  Short sessions now store a shape less often than before.

## Non-functional requirements

- N1: No schema change and no migration. Shapes stored before this change stay and are not relearned on their own;
  only a delete (S6) leads to relearning.
- N2: Memory stays bounded: at most 32 positions per segment as today, plus per-car state for at most the cars of
  one session.
- N3: The delete endpoint is reachable anonymously, but unlike the session delete without a secret
  ([0011](../../docs/decisions/0011-the-session-code-stays-unpublished.md)), and only with `DELETE`, never `GET`
  ([Web API](../../docs/areas/web-api.md)). Unlike every other endpoint it grants no cross-origin access, so a web
  page of another origin cannot send it; same-origin calls and clients outside a browser can. It touches the security
  area *Anonymous Web API* of `.squad/project.md`.
- N4: The delete is logged (request and result) and traced as an API activity like the other track endpoints; no new
  metric.
- N5: No new configuration: the thresholds (90 %, 2 completed laps, 0.5 m) are fixed in the code.
- N6: The six recordings in `F1Server.Tests/SampleData/TrackShape` end before any car completes a lap. Replayed, they
  store no shape under the new rule, and the outline built from each replay still has the quality the replay test
  checks today. A synthetic packet stream in which cars complete 2 laps shows that a shape is stored.

## Acceptance criteria

- AC1: A shape is stored only when no gap is longer than 50 m, at least 90 % of the segments hold a position and at
  least 2 completed laps were counted over all cars, at the first crossing of a car on the race track at which all three hold (S2); one lap of
  one car never stores a shape; the thresholds are fixed, not configurable (S1, S2, E7, N5).
- AC2: A completed lap is counted as E1 and E2 say: the previous crossing of the same car seen on the race track, a
  flying lap into an in-lap counted, no extra lap from a flashback across the line (E1, E2).
- AC3: No position of a car with driver status in lap reaches the outline (S3).
- AC4: A position of a car less than 0.5 m away from that car's last accepted position is ignored; only a position
  taken over becomes the last accepted one; other cars are not affected (S4, E3).
- AC5: A new position for a full segment replaces its oldest position; the stored number of positions is the number
  the outline was built from; a segment never holds more than 32 positions (S5, N2).
- AC6: `DELETE api/Tracks/Track/{trackId}/Shape/{gameVersionId}` answers `204 No Content` and removes the shape and
  its points when one exists, `404 Not Found` when none exists and `500 Internal Server Error` without a body
  of its own when the delete fails, leaving the shape; 204 or 404 follows from what the delete removed (E4); a cross-origin preflight for it gets no `Access-Control-Allow-Origin`; it is logged and traced (S6, E4, E5, N3, N4).
- AC7: After a delete, the next recorded session on that track and game version learns and stores the shape again;
  a session that found the shape at its start learns nothing (S7, E6).
- AC8: Replaying each of the six recordings stores no shape, and the outline built from each replay, without storing
  it, passes the replay test's quality checks. A synthetic packet stream in which cars complete 2 laps stores a shape.
  No schema change (N1, N6).

## Out of scope

- A user interface for the delete (the web app is unchanged).
- Automatic relearning or replacing of existing shapes, and relearning within the session of the delete (N1, E6).
- A car entering the pit entry while its driver status is still on track (a race): its positions before the pit lane
  line still count; more positions and the median (S5) are relied on to outvote them.
- Speed data from other packets for the standing-car rule.

## Open questions

- Is the shape-only race-track check used by other code (the issue asks)? Answered: no, the code calls it only from
  the shape recorder; the replay test uses it too. Changing it for the recording affects nothing else.
- What if a recording cannot meet the thresholds (N6)? Answered: by the Product Manager (M1 in *Challenge*): the
  thresholds stay, and AC8 is restated instead of lowering them.
- The issue compares a position with the car's previous accepted one "in the same segment". Answered: the comparison
  is with the car's last accepted position, so a position from an earlier lap in that segment never rejects one (AC4).
- How does a failed delete answer? Answered: `500` (Lead), as the write reports failure and the shape stays (E5).
- Does `docs/ARCHITECTURE.md` describe the rules (the issue asks)? Answered: the rules have one home in the area
  document; `ARCHITECTURE.md` points to it and changes only where its *Learned track shapes* section stops being true.

## Area documents

- `docs/areas/track-shapes.md`: *Learning a shape* — in-lap cars contribute no positions, the standing-car rule;
  *Building the outline* — the full segment replaces its oldest position; *When a shape is stored* — the three
  conditions and what a completed lap is; *Storage per track and game version* — a shape is deleted only through the
  delete endpoint and relearned afterwards; *Endpoints* and *Limits and errors* — the delete endpoint and its answers.
- `docs/areas/web-api.md`: the list of changing endpoints under *No authentication* names deleting a track shape.

## Challenge

- M1 (AC8/N6 contradict AC1/E1: the six recordings end before any car completes a lap, 0 completed laps in all six,
  so only a lap threshold of 0 lets them store a shape): accepted as a conflict between two requirements of the issue
  (no shape after a single lap of one car; lower the thresholds rather than weaken the replay test). The fixtures
  cannot satisfy both, so the choice went to the Product Manager, who chose option (c). AC1 is unchanged. AC8 and N6
  now say that the six replays store no shape, that the outline built from each replay is still checked for quality
  without being stored, and that a synthetic packet stream in which cars complete 2 laps shows the store. The rejected
  options were (a) longer recordings from the Product Manager and (b) a weaker rule that breaks the issue's first
  acceptance criterion.
- m1 (define "last accepted position"; a crawling car is thinned, not excluded): accepted — S4 and AC4 say that only a
  position taken over updates it, and S4 that a crawling car is thinned.
- m2 (can a crossing that counts no lap trigger the store?): accepted — yes, any crossing of a car on the race track
  triggers once all three conditions hold, as today's trigger does (S2, AC1).
- m3 ("stayed on the race track" in E1 is the existing race-track check including in-lap; the in-lap rule only filters
  positions): accepted — E1 states it.
- m4 (500 body; 204/404 from the rows the delete removed, not a check before): accepted — E4, E5 and AC6 state that
  the 500 has no body of its own (corrected while planning: an empty body would break the problem-details rule of
  [Web API](../../docs/areas/web-api.md), which every 4xx/5xx without a body of its own follows) and that the delete's own result decides, with concurrent deletes answering 204 once.
