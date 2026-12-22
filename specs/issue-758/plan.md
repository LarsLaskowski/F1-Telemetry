# Plan: Sprint shootout rule marks every later race at the track as sprint

Source: Issue #758
Tier: standard — the rule that labels a race as sprint changes its result, in every session endpoint and the championship assignment.
Security areas touched: none

## Problem / root cause

`SprintRaceDetector.IsSprintRace` (`F1Server.Service/Sessions/SprintRaceDetector.cs`, lines 48–54) asks whether *any*
sprint shootout with a lower database id exists among the finished sessions of the track and game version. One sprint
weekend therefore turns every later race there into a sprint.

Consequence in the championship: the assignment uses the same rule, so such a Grand Prix was stored in the sprint slot.
Once the label is right, assigning the race again fills the race slot but leaves the session in the sprint slot too
(`ChampionshipService.SetChampionShipSession` never clears another slot), so it would score race and sprint points.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | The shootout rule has no bound | `SprintRaceDetector.cs`, `group.Any(s => s.SessionDbId < race.SessionDbId && …)` | confirmed |
| 2 | All readers share this one method: list, `Session/{id}`, `SessionsOfTrack/{trackId}`, championship assignment | `SessionService.cs` 145, 215, 410; `ChampionshipService.cs` 833 | confirmed |
| 3 | In F1 24 and F1 25 the sprint race directly follows the shootout; qualifying and the Grand Prix, sent as race 2, come after it | `m_weekendStructure` decoded from `F1Server.Tests/SampleData/F1-2024-ShanghaiSprint-Session.packet` and `TrackShape/F1-2025-Shanghai-Qualifying3.packets.gz`: both `1, 10, 11, 12, 15, 5, 6, 7, 16` (practice 1, shootout 1–3, race, qualifying 1–3, race 2) | confirmed |
| 4 | F1 23 and F1 26 also run no session between shootout and sprint race | to verify: decode the session order of a recorded F1 23 and F1 26 sprint weekend; owner: the Product Manager, once such a recording exists, not part of this change (accepted in record 0029). The samples hold no such weekend, and F1 23 sends no weekend structure. If another session did lie between, the race 2 rule would still label the sprint once a race 2 follows | unverified |
| 5 | `group` arrives in no guaranteed order | `LoadFinishedSessionsOfTrackAsync` has no `OrderBy`; `SessionsOfTrack` orders by creation time | confirmed |
| 6 | The assignment writes all four slots, so a slot set to `null` is stored | `ChampionshipService.cs` 768–777 (`RefreshAsync`) | confirmed |
| 7 | Record 0013 is unreleased | commit `af37999` is not an ancestor of `v1.19.1`, the newest tag of `git ls-remote --tags origin` | confirmed |
| 8 | The four code files below carry no analyzer diagnostic, and the two production edits add none (RH2008 included) | SARIF build in a scratch worktree, before and after trial edits | confirmed |

## Acceptance criteria

- AC1: After a complete sprint weekend (shootout, race, qualifying, race 2), a race of a later weekend at the same track and game version is reported as race (`10`), and the sprint race of that weekend still as sprint (`100`).
- AC2: A race is not marked by a sprint shootout when another finished session of the same track and game version — practice, qualifying, race, race 2 or race 3 — lies between them by database id, in whatever order the sessions are passed.
- AC3: A race whose preceding finished session (same track and game version, by database id) is a sprint shootout of any type is still reported as sprint.
- AC4: `AddToChampionship` stores the race of a later weekend in the race slot and leaves the sprint slot as it was.
- AC5: When a race is assigned to the race slot and the sprint slot of that track holds the same session, the sprint slot is emptied in the same write; a different session in the sprint slot stays.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `SprintRaceDetectorMarkSprintRacesKeepsRaceOfLaterWeekend` | `F1Server.Tests/Service/SprintRaceDetectorTests.cs` |
| AC2 | `SprintRaceDetectorMarkSprintRacesKeepsRaceWithSessionAfterSprintShootout` (`[DataRow]`: Practice1, Qualifying3, Race, Race2, Race3 between; finished sessions passed unsorted) | `F1Server.Tests/Service/SprintRaceDetectorTests.cs` |
| AC3 | existing `SprintRaceDetectorMarkSprintRacesMarksRaceAfterSprintShootout` (add the category; passes before the fix) | `F1Server.Tests/Service/SprintRaceDetectorTests.cs` |
| AC4 | `ChampionshipControllerAddToChampionshipAssignsRaceOfLaterWeekendAsRace` (sprint slot already holds the sprint race of the first weekend) | `F1Server.Tests/WebApi/Controllers/ChampionshipControllerTests.cs` |
| AC5 | `ChampionshipControllerAddToChampionshipEmptiesSprintSlotOfReassignedRace` (slot prepared with `AddChampionshipTrack`; no shootout stored). The "different session stays" half is AC4's test, which carries both ids | `F1Server.Tests/WebApi/Controllers/ChampionshipControllerTests.cs` |

## Approach

1. `IsSprintRace`: take the session of `group` with the highest `SessionDbId` below the race's (`Where` + `MaxBy`, no
   reliance on order) and return `true` when its type is in the existing range `SprintShootout1`–`OneShotSprintShootout`.
   The race 2 rule below it stays as it is. Update the method's `<returns>` text.
2. `SetChampionShipSession`, case `Race`/`Race2`: after setting `RaceSessionId`, set `SprintSessionId` to `null` when it
   equals the assigned session id.

No query, contract or schema change. Stored labels do not exist, so the session endpoints are right after the update;
a championship slot filled wrongly earlier is corrected by assigning the race again.

Early draft PR: no

## Options considered

1. **The shootout must be the last finished session before the race** — chosen: matches the weekend structure the game
   sends (fact 3) and also protects a Grand Prix after a skipped or deleted sprint race when qualifying was driven.
2. **No other race between shootout and race** (the issue's first example) — labels the next Grand Prix as sprint when
   the sprint race was skipped, left unfinished or deleted, although qualifying lies between.
3. **A time window** (the issue's second example) — a career weekend can be played over weeks and two weekends in one
   evening, so any length is wrong for someone; it would also need the creation time in the shared view data.
4. **Store the game's weekend link or structure per session** — exact, but a migration for three providers, no data for
   stored sessions and none before F1 24.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1Server.Service | `Sessions/SprintRaceDetector.cs` | shootout rule bounded |
| F1Server.Service | `Championships/ChampionshipService.cs` | sprint slot emptied on reassignment |

## Signatures (for the Dev's skeleton)

none

## Test files

- `F1Server.Tests/Service/SprintRaceDetectorTests.cs` — the Tester also adapts
  `SprintRaceDetectorMarkSprintRacesKeepsOtherSessionTypes`: its list has Qualifying3 (id 3) between SprintShootout1
  (id 2) and the race; swap the two entries, in the expected list too, so the shootout directly precedes the race. The
  race's label (sprint) also holds
  through the race 2, so it would pass unchanged, but its summary speaks of the shootout.
- `F1Server.Tests/WebApi/Controllers/ChampionshipControllerTests.cs` — new tests take unused `AddGameVersion` numbers.

Existing call sites of a changed signature: none. Files no unit test can cover: none.

## Areas

- `docs/areas/sessions.md (+25 words)`, 2606 words now
- `docs/areas/championships-statistics.md (+30 words)`, 1720 words now

## Documentation updates

Owner: Dev, after the code is green.

- `docs/areas/sessions.md`, *Endpoints*, session type `100`: the shootout half becomes "the finished session directly
  before it by database id is a sprint shootout (`14`–`18`)"; add that a shootout therefore marks no race of a later
  weekend. Add record 0029 to *Related decisions*.
- `docs/areas/championships-statistics.md`, *Assigning a session*: a race assigned to the race slot that the sprint slot
  still holds is removed from the sprint slot in the same write.

Swept `docs/` and `README.md` for "sprint": no other statement of the rule; `docs/ARCHITECTURE.md` does not mention it.

## Architecture check

No guarantee of `docs/ARCHITECTURE.md` or `.squad/project.md` is touched: no schema change, controllers unchanged,
database access stays in the repositories.

## Security considerations

- [x] Limits on parsed input: no limits, no input is parsed.
- [x] Exceptions that reach a user-visible message: none.

## Decision records

- `docs/decisions/0029-a-sprint-shootout-marks-only-the-race-directly-after-it.md` (Proposed)
- `docs/decisions/0013-one-sprint-race-rule-for-every-session-endpoint.md` (unreleased, edited in place: the "no time
  window" consequence now points to 0029)

## Out of scope / follow-ups

- The race 2 rule has a similar gap: a race of an earlier weekend is marked by the race 2 of a later one when no race
  was finished between them (sprint race skipped or deleted). Own linked issue: the sessions that may lie between a
  race and its race 2 differ per game year and for F2, which the samples do not settle.

## Challenge notes

The core of the plan holds up. I checked these points by reading code and decoding samples; I ran no build or tests.

- **Root cause (fact 1) and shared use (fact 2):** confirmed. The rule is the unbounded `group.Any` in `/home/user/F1-Telemetry/F1Server.Service/Sessions/SprintRaceDetector.cs`. The three session endpoints and the championship assignment all go through this detector.
- **Fact 3:** confirmed. `F1-2024-ShanghaiSprint-Session.packet` and `TrackShape/F1-2025-Shanghai-Qualifying3.packets.gz` both contain the bytes `1,10,11,12,15,5,6,7,16`. `PacketToXBase.AdjustSessionType` maps 10–12 to shootout 1–3, 15 to race and 16 to race 2.
- **"Last finished session" rule:** time trials cannot hide a shootout, because they are not recorded (decision record 0008, `PacketToSessionData.cs:420`).
- **Need and tier:** the issue describes a real defect, and `standard` fits.

I found no simpler alternative that is also correct. The objections below are all minor.

1. **minor: the mirrored slot case is left open (Dev, Tester).**
   - **Problem:** Approach step 2 empties the sprint slot when the same session goes to the race slot, but not the reverse. `SetChampionShipSession`, case `Sprint` (`ChampionshipService.cs`), sets only `SprintSessionId`. `MoveSprintRaceAsync` returns early unless the assigned session is a race 2.
   - **How it is reached:** A race with no stored shootout is assigned to the race slot. Its race 2 then finishes, so the race is now labelled sprint. `IsSessionInChampionshipActiveAsync` checks only the sprint slot and returns false, so the web app allows adding the race again (`sessions.component.ts:226`). After that the same session is in both slots and scores twice.
   - **Instruction:** In case `Sprint`, also set `RaceSessionId` to `null` when it equals the assigned session id. Add a test for it next to AC5's, and word the sentence in `docs/areas/championships-statistics.md` for both directions. If this is left out on purpose, say so under *Out of scope*.
   - **Why minor:** it existed before this change, and assigning the race 2 replaces the race slot and so repairs it.

2. **minor: the correction advice is too broad (Lead for record 0029, Dev for the area document).**
   - **Problem:** The plan ("corrected by assigning the race again") and the last consequence of record 0029 hold only for the newest running championship of the game version. `FindRunningChampionshipAsync` (`ChampionshipService.cs:442-453`) always picks the highest id that is not finished.
   - **Effect:** For a wrong slot in an older season, assigning the race again leaves that season unchanged. If the newest season contains the track, it overwrites that season's slot instead.
   - **Instruction:** Limit the sentence to "in the championship that currently receives sessions (record 0015)", and state that slots in older championships stay as they are.
   - **Why minor:** only the wording changes, not the code.

3. **minor: the F1 23 half of fact 4 is probably moot (Lead).**
   - **Problem:** The plan and record 0029 treat the F1 23 session order as an open risk. `/home/user/F1-Telemetry/docs/F1 2023 Telemetry.md` (lines 159-161 and 181-183) lists only session types 0–13, with no sprint shootout. The shootout types first appear in the F1 24 document (lines 1472-1476).
   - **Instruction:** Write that, by the documented F1 23 format, the shootout rule does not apply to F1 23 and only the race 2 rule does. Keep F1 26 as the one unconfirmed order, and drop the F1 23 recording from the Product Manager's follow-up.
   - **Why minor:** it does not affect the implementation.

4. **minor: fixture trap in AC5's test (Tester).**
   - **Problem:** The plan prepares the slot with `AddChampionshipTrack`. `ControllerTestData.AddChampionship` already adds an empty championship track for the same `TrackId`. Using both gives two rows for one track, and `SaveSessionToChampionshipAsync` takes one with an unordered `FirstOrDefaultAsync`, possibly the empty one.
   - **Instruction:** Create the championship with `AddChampionshipWithState(..., isFinished: false, trackId: null)`, then add the single prepared track with `AddChampionshipTrack`. Assert both that the sprint slot is empty and that the race slot holds the session.
   - **Why minor:** it is a test setup detail and needs no plan change.
