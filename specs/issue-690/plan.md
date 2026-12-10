# Plan: Demo: recorded live session plays at about half speed

Source: Issue #690
Tier: standard — the demo's replay speed and the demo data script's commands change (behavior, no security control).
Security areas touched: none

## Problem / root cause

`F1ServerApp/demo/export-demo-data.mjs`, `record()`: a positions frame gets `time: elapsed()` (line 201) and a live
session data frame `time: elapsed()` (line 225), the wall-clock time since the first accepted frame. The replay that
fed the server ran slower than real time, so the committed `F1ServerApp/src/demo-data/live/recording.json` spans
600 s of `time` but 335 s of `sessionTime`. `DemoHubConnection.tick` / `findFrameIndex`
(`F1ServerApp/src/app/demo/demo-hub-connection.ts`, lines 132–192) sends a frame once its `time` is due, so the demo
plays at the recorded pace. Frame 0 (`sessionTime` 0, `frameIdentifier` 0, a stale snapshot with the same car data
as frame 1) arrived 8.59 s before frame 1, which makes the 8.6 s standstill at the start of every loop.

Related defect: `--skip` is measured in wall-clock time too (`Date.now() - firstPositionsTime`, line 190), so with
a slow replay it skips fewer session seconds than asked. Fixed here on the same time base.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The committed recording has 3322 positions and 600 session data frames; `duration` 600101 | node read of `recording.json` | confirmed |
| 2 | Frame 0: `time` 0, `sessionTime` 0; frame 1: `time` 8590, `sessionTime` 0.100096755; last: `time` 600001, `sessionTime` 335.26746 | same read | confirmed |
| 3 | Median gap: 201 ms of `time`, 100 ms of `sessionTime`; the largest `sessionTime` gap is 400 ms; no gap above 1 s | same read | confirmed |
| 4 | `sessionTime` is strictly increasing over the whole file, frame 0 included (0 < 0.1001) | same read: 0 non-increasing pairs | confirmed |
| 5 | The issue's retime rule 1 ("drop leading frames until `sessionTime` is strictly increasing") removes frame 0 | follows from fact 4: it removes nothing; the plan drops frames with `sessionTime <= 0` as well (Approach) | refuted |
| 6 | The session data follows the session time: `sessionTimeLeft` falls from 7200 to 6864 (336 s) | same read | confirmed |
| 7 | Session data frames arrive about 1 s apart (median 1004 ms); 8 of them before frame 1's old `time` | same read | confirmed |
| 8 | `docs/ARCHITECTURE.md` promises real-time playback ("same messages and rates as the hub") | `grep` finds no such text; `docs/areas/web-app.md` (*Demo build*) says frames are "sent at their recorded times"; no ARCHITECTURE.md edit needed | refuted |
| 9 | The player needs no change: it plays any non-decreasing `time` and loops at `duration` | `demo-hub-connection.ts` lines 141–192 | confirmed |
| 10 | The script has no test runner: Vitest covers `src/**/*.spec.ts` (`tsconfig.spec.json`), the .NET coverage gate measures no frontend file, SonarQube excludes `F1ServerApp/**` (`ci.yml` line 151) | the files named | confirmed |
| 11 | A spec can import the recording: `resolveJsonModule` is on (`tsconfig.json`) and app code imports `package.json` (`footer.component.ts` line 3) | the files named | confirmed |
| 12 | Importing the 5.8 MB `recording.json` into a spec keeps the type check and the Vitest run usable | to verify: the Tester times *Frontend test* with and without the new spec in step 5 and reports both | unverified |
| 13 | `src/demo-data/` and `demo/` are outside the web app's Docker context (`F1ServerApp/.dockerignore`), and the image build runs no tests | `.dockerignore`, `Dockerfile` line 23 | confirmed |
| 14 | A replay faster than real time still yields few frames, since the server sends live positions at a fixed wall-clock rate | `positionsInterval` comment (script line 26); [Live session](../../docs/areas/live-session.md) | confirmed |

## Acceptance criteria

- AC1: In the committed `recording.json`, `positions[0].time` is 0 and `(positions[last].time - positions[0].time) / 1000`
  equals `positions[last].sessionTime - positions[0].sessionTime` within 2 % of the latter.
- AC2: In the committed recording, `time` is strictly increasing, the median gap between two positions frames is
  between 90 and 110 ms, and no gap is larger than 1000 ms (the first one included); every positions frame has
  `sessionTime > 0`.
- AC3: In the committed recording, `sessions[0].time` is 0, the session `time`s are non-decreasing, each equals the
  `time` of a positions frame, and `duration` is `positions[last].time + 100`.
- AC4: `npm run demo:verify` fails with exit code 1 and the error text
  ``live/recording.json plays <P> s but covers <S> s of session time; run "npm run demo:retime".`` (P and S with one
  decimal) on a recording whose spans differ by more than 2 % (the `origin/main` file: P 600.0, S 335.3), and
  succeeds on the committed data; without a recording it skips the time check.
- AC5: `npm run demo:retime` turns the `origin/main` recording into the committed one, and running it again on that
  result writes a byte-identical file.
- AC6: `record` stamps positions and session data frames on the session-time base of Approach, applies `--skip` and
  `--duration` in session seconds, and runs `verify` (with the time check) at its end.
- AC7: `npm run build:demo` and *Frontend test* (`.squad/stack.md`) succeed, `demo-hub-connection.spec.ts` unchanged.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `AC1: plays the committed recording at the session time` | `F1ServerApp/src/app/demo/demorecording.spec.ts` |
| AC2 | `AC2: keeps the committed frames about 100 ms apart` | `F1ServerApp/src/app/demo/demorecording.spec.ts` |
| AC3 | `AC3: starts the session data with the recording` | `F1ServerApp/src/app/demo/demorecording.spec.ts` |
| AC4 | check: the Dev runs `demo:verify` on the committed data (exit 0) and with `--out` on a scratch folder holding the `origin/main` `live/recording.json` (`git show`), exit 1 and the exact text, and on an empty scratch folder (exit 0); the runs quoted in its report | — |
| AC5 | check: the Dev runs `demo:retime` once on `src/demo-data` (the committed result), then again and shows `git diff --stat` empty | — |
| AC6 | check: Reviewer reads `record()` against Approach; the Dev runs `node demo/export-demo-data.mjs --help` (starts, usage lists `retime`). A real recording needs a server and a game recording the session lacks: not run, said in the report | — |
| AC7 | CI: *Build Angular app* job; the Dev runs `npm run build:demo` and *Frontend test* locally after *Frontend restore* | — |

Each test reads `../../demo-data/live/recording.json` by a JSON import (cast through `unknown` to `DemoRecording`)
and starts its `it` text with its id, as `showsession.component.spec.ts` does. All three fail on the `origin/main`
data (AC1: 600.0 vs 335.3; AC2: 201 ms median, 8590 ms gap, frame 0 at `sessionTime` 0; AC3: session times such as
1865 are no positions frame's time).

## Approach

All changes are in `F1ServerApp/demo/export-demo-data.mjs` unless named. Shared helpers, used by `record` and
`retime`, so the rule exists once:

- `isNextFrame(sessionTime, lastSessionTime)`: true when `sessionTime > 0` and (`lastSessionTime` is `null` or
  `sessionTime > lastSessionTime`).
- `toFrameTime(sessionTime, firstSessionTime)`: `Math.round((sessionTime - firstSessionTime) * 1000)`.
- `recordingDuration(positions)`: `positions[positions.length - 1].time + positionsInterval`.

**record.** `startTime`, `firstPositionsTime` and `elapsed()` go. On a positions frame of the bound session that
passes `isNextFrame` against the last seen `sessionTime`: the first such frame sets `skipStartSessionTime`; frames
with `sessionTime - skipStartSessionTime < options.skip / 1000` are skipped; the first frame after that sets
`firstSessionTime`; `time = toFrameTime(...)`. The progress line uses that time (every 10 s of it, text unchanged);
the recording finishes once `time >= options.duration`. A session data frame of the bound session arriving after the
first accepted positions frame gets the `time` of the latest accepted positions frame. `sessions[0].time = 0`,
`duration = recordingDuration(positions)`, and the closing `verify` stay.

**retime** (new command, `options.outputFolder` only): reads `<out>/live/recording.json` (missing: error
`No recording found at <path>.`); keeps the positions frames that pass `isNextFrame` against the last kept one
(drops frame 0 here); remembers each kept frame's old `time`, then sets `time = toFrameTime(sessionTime, first kept
sessionTime)`; walks the session frames in order with a pointer into the kept frames and gives each the new `time` of
the last kept frame whose old `time` is `<=` its own, else 0; sets `sessions[0].time = 0` and `duration`; writes with
`writeJson` (same format and anonymization as `record`), prints
`Recording of <n> s written to <path>` like `record`, then runs `verify`. No positions frame left: error
`The recording has no positions frame with a session time.` Session frames are never dropped.

**verify.** After the name check: when `<out>/live/recording.json` exists and has at least two positions frames,
`P = (last.time - first.time) / 1000`, `S = last.sessionTime - first.sessionTime`; when `|P - S| > 0.02 * S` it
throws the AC4 text with `toFixed(1)` values. No extra output on success.

**CLI.** `main` gets `case 'retime'`; the header comment and `usage` name `retime` (`<record|export|verify|retime>`,
one line: "Times an existing recording by its session time"); `F1ServerApp/package.json` gets
`"demo:retime": "node demo/export-demo-data.mjs retime"` after `demo:verify`.

**Data.** The Dev runs `npm run demo:retime` on `src/demo-data` once; `recording.json` changes, nothing else in
`src/demo-data` (`api/livesessiondata.json` is `sessions[0].data`, unchanged).

Console output of the script: layout free for the Tester, approved in step 9, except the AC4 text.

Early draft PR: no

## Options considered

- Play back by `sessionTime` in `DemoHubConnection` instead of repairing the data — lost: a second clock in the
  player, and session data frames carry no session time (record 0019).
- Scale the recorded times by a factor — lost: hides the defect for one file, keeps the stutter (0019).
- Drop only leading non-increasing frames, as the issue words it — lost: keeps frame 0 (fact 5).
- Keep `--skip` on wall-clock time, as the issue leaves it — lost: the same slow-replay defect.
- Move the time logic into a TypeScript module the script imports, for unit tests — lost: ties the script to Node's
  type stripping and moves tool code into the app tree (record 0020).

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1ServerApp | `demo/export-demo-data.mjs` | helpers, `record`, `retime`, `verify`, CLI |
| F1ServerApp | `package.json` | `demo:retime` script |
| F1ServerApp | `src/demo-data/live/recording.json` | retimed |
| F1ServerApp | `src/app/demo/demorecording.spec.ts` | new (Tester) |

## Signatures (for the Dev's skeleton)

None: no member a test or another type calls; the script's functions are private to it (Approach). Step 4 has
nothing to build.

## Test files

`F1ServerApp/src/app/demo/demorecording.spec.ts` (new).

Existing test code that calls a changed signature: none.

Files of the change no unit test can cover: `F1ServerApp/demo/export-demo-data.mjs` — a hand-run Node script without
a test runner (fact 10); its output is tested through the committed recording, its commands by the AC4–AC6 checks.
No coverage exclusion: no measure includes it (record 0020).

## Areas

- `docs/areas/web-app.md` (+60 words, now 2301): *Demo build* — the bullet on the live hub replay says a positions
  frame's time is its session time since the first frame and a session data frame takes the time of the positions
  frame before it, so the replay runs at the session's speed; the bullet on the script names `demo:retime` and that
  `demo:verify` fails when the two spans differ by more than 2 %; *Related decisions* lists 0019 and 0020.

## Documentation updates

All the Dev's, after the code is green:

- `F1ServerApp/README.md`, *Demo (GitHub Pages)*: step 3 — without real time the replay is too fast and the recording
  gets few frames (no longer "compressed"); `--skip` and `--duration` count session seconds; a new paragraph after
  step 5 for `npm run demo:retime` (repairs a recording made with arrival times, then `verify` runs); step 5 says
  `verify` also checks the recording's timing.
- `docs/areas/web-app.md`: as *Areas*.
- `docs/ARCHITECTURE.md`: none (fact 8; the demo's structure is unchanged).
- Changelog: none exists; the PR carries its release-notes label.

## Architecture check

The demo still swaps only `HttpClient` and `SignalrService` at DI level; the player and every component are
unchanged. No guarantee of `.squad/project.md` is touched: no server, hub, schema or version change.

## Security considerations

- [x] No limits on parsed input: the script reads its own committed JSON.
- [x] Exceptions reaching a user: the script's own error texts (`No recording found at <path>.`, `The recording has
  no positions frame with a session time.`, the AC4 text) on the maintainer's console; none in the web app.

## Decision records

- `docs/decisions/0019-the-demo-recording-is-timed-by-the-session-time.md` (Proposed)
- `docs/decisions/0020-the-demo-data-script-is-checked-by-running-it.md` (Proposed)

## Out of scope / follow-ups

- Why the replay ran slower than real time (the issue excludes it).

## Challenge notes

### Devil's Advocate, mode plan: issue #690 (`specs/issue-690/plan.md`)

The plan holds up on the main points. I checked its claims against the code and the committed data:
- **Root cause is right.** `record()` in `/home/user/F1-Telemetry/F1ServerApp/demo/export-demo-data.mjs` stamps frames with `elapsed()` (lines 175, 201, 225), and `--skip` runs on the wall clock (line 190). The player plays by `time` (`/home/user/F1-Telemetry/F1ServerApp/src/app/demo/demo-hub-connection.ts` lines 141–192).
- **Fact 5 is right to drop frame 0.** Frame 0 has the same car data as frame 1 and `frameIdentifier` 0, but its `sessionTime` is 0, so the issue's "strictly increasing" rule would keep it.
- **I simulated the planned retime on the committed `recording.json` with node.**
  - It keeps 3321 frames with no duplicate rounded times.
  - The median gap is 100 ms and the largest 400 ms; the last time is 335167.
  - The 8 session frames that came before old frame 1 (old times 0 to 7861, all with `sessionTimeLeft` 7200) all map to time 0.
  - The last session frame (old time 599862, `sessionTimeLeft` 6864) maps inside the range.
  - So AC1, AC2 and AC3 can be met.
- **AC5 (a second run gives an identical file) holds.** On a second run, old time equals new time for every frame, and `writeJson` with no names is a plain `JSON.stringify` (lines 114–120).
- **AC4 needs no `--name`.** `verify` (lines 412–433) runs without names.

#### Objections

1. **minor:** In `record`, compare against the last accepted frame, not the last seen one. Approach (*record*) says a frame must pass `isNextFrame` "against the last seen `sessionTime`", but *retime* compares "against the last kept one". If `lastSessionTime` follows every frame seen, one frame that goes backwards (for example a flashback in the replayed session) lowers the reference point. The frames after it are then accepted with times below ones already recorded, and `findFrameIndex` (`demo-hub-connection.ts` line 186) stalls on a non-increasing `time`. Instruction for the Dev: in `record`, update `lastSessionTime` only for a positions frame that passes `isNextFrame`, the same rule as `retime`.

2. **minor:** Fact 12 is unverified, and the plan has no fallback if importing the 5.8 MB recording into a spec turns out too slow. `/home/user/F1-Telemetry/F1ServerApp/src/demo-data/live/recording.json` is 5,830,197 bytes. A JSON import makes TypeScript infer a literal type for all 3322 positions frames and their car tuples. I could not time it here because `F1ServerApp/node_modules` is not installed. Instruction for the Tester: import the file once, in `demorecording.spec.ts` only, and report *Frontend test* timings with and without the spec. If the type check or the test run slows down noticeably, take that to the Lead before going on. The alternative is to have `verify` check AC2 and AC3 next to the AC4 check and cover them through the Dev's check runs.
