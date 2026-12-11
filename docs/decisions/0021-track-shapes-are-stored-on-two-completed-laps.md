# 0021: A track shape is stored only after 90 % coverage and two completed laps

- **Status:** Proposed
- **Date:** 2026-12-11
- **Area:** Track shapes
- **Source:** Issue #693
- **Supersedes:** —

## Context

A learned outline was stored at the first start/finish crossing after the lap had no gap longer than 50 m. That could
happen within the first lap of one car, with most of the outline interpolated. A segment kept its first 32
positions, so a car that stood or crawled off the line filled it. A car on its in-lap that turned into the pit entry
still counted until the pit lane line. Because a stored shape is never replaced, one bad lap became the outline for
a whole game year. The six replay recordings in the tests end shortly after a shape was learned under the old rule
and contain no completed lap.

## Options considered

1. **Store on more evidence: no gap over 50 m, at least 90 % of segments with a position, at least 2 completed laps
   over all cars** (the issue). A single lap of a single car never stores a shape.
2. **Fill ratio only, no lap count.** Lets the six recordings store a shape, but one car at 60 Hz fills nearly every
   segment in one lap, so a single lap would still store. Rejected by the Product Manager.
3. **Longer recordings with two completed laps each.** Keeps the old replay assertion, but needs new recordings from
   the Product Manager. Rejected by the Product Manager in favor of option 1 with restated replay tests.
4. **Flashback detection by lap number** instead of by lap distance. Needs the lap number in every test packet;
   a backward jump of the lap distance by more than half the track length detects the same case from data the
   recorder already follows.
5. **Standing-car rule in the outline builder.** Its positions carry no car, so the rule would need a car index on
   every position; the recorder already follows each car.

## Decision

Option 1. A completed lap is a crossing of a car whose previous crossing was seen while it stayed on the race track
(the existing check, in-lap included). A backward crossing (flashback) forgets the car's previous crossing. Positions
of in-lap cars are not used. A car's position less than 0.5 m from its last accepted position is ignored. A full
segment replaces its oldest position. The three thresholds are constants of the recorder. The replay tests check
that the six recordings store no shape and that the outline built from each replay still has the expected quality.
Storing is shown with synthetic packets. The rules are stated in [Track shapes](../areas/track-shapes.md).

## Consequences

Short sessions store a shape less often, and a qualifying run with one flying lap per car needs two cars. Shapes
stored before this change stay; replacing one needs the delete of
[0022](0022-a-learned-track-shape-can-be-deleted.md). A car entering the pit entry while still on track (a race)
contributes positions until the pit lane line, which the median and the ring buffer are relied on to outvote.
