# 0019: The demo recording is timed by the session time

- **Status:** Proposed
- **Date:** 2026-12-10
- **Area:** Web app
- **Source:** Issue #690
- **Supersedes:** —

## Context

The demo replays `F1ServerApp/src/demo-data/live/recording.json` by the `time` of its frames. The recorder
(`F1ServerApp/demo/export-demo-data.mjs`, `record`) stamped every frame with its arrival time, so the replay that fed
the server during the recording froze its own pace into the file: the committed recording spans 600 s of arrival time
but 335 s of session time, and the demo runs at about half speed. The original game recording is not available to
record again.

## Options considered

1. **Stamp the frames with the session time, and retime the committed file** — the recording no longer depends on how
   fast the replay fed the server; an existing file is repaired by a `retime` command, and `verify` refuses a file
   whose times do not follow the session time.
2. **Leave the file and play it back by `sessionTime` in the demo** — no data change, but the demo then carries a
   second clock beside the one every other message uses, and the session data frames, which have no session time,
   still arrive at the recorded pace.
3. **Scale the recorded times by a factor in the demo** — one constant, but it hides the defect for one file only and
   leaves the stutter of uneven arrival gaps.
4. **Find out why the replay ran slower than real time** — explains the cause but repairs nothing that is committed;
   out of scope by the issue.

## Decision

A positions frame's `time` is its session time in milliseconds since the first accepted frame, and a session data
frame takes the `time` of the latest positions frame before it (option 1); `verify` fails on a recording whose
playback span and session span differ by more than 2 %. The rules are in [Web app](../areas/web-app.md).

## Consequences

- The demo plays at the session's speed whatever the pace of the replay was; a replay faster than real time still
  thins out the frames, since the server sends live positions at a fixed wall-clock rate.
- A positions frame whose session time is not later than the last accepted one is dropped: a rewind of the session
  time (a flashback) freezes the recording until the session time passes the last frame again.
- The demo player stays unchanged.
