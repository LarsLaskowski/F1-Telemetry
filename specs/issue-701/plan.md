# Plan: Track map gives RB an orange fallback colour close to McLaren

Source: Issue #701
Tier: standard — `getTeamColor` gets a new rule checked before the table and new table entries, which changes the colour of the track map and its legend for users; no security control changes.
Security areas touched: none

Scope settled by the Product Manager (option A): only the F1 constructors of the seed get fixed colours; F2, classic,
supercar, safety car, My Team, Konnersport, APXGP and generic names keep the stable hash colour (follow-up issue).

## Problem / root cause

`F1ServerApp/src/app/utils/trackmap.ts`, `getTeamColor` (line 141): the lower-cased name is matched against
`teamColors` (lines 42–60) with `name.includes(part)`; nothing matches `rb`, so it falls through to the hash,
`hsl(32, 70%, 55%)`, next to McLaren's `#FF8000`. Renault, Racing Point and Toro Rosso have no entry either.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `getTeamColor` matches by substring and falls back to `hsl(hash, 70%, 55%)` with `hash = (hash*31 + code) % 360` | `trackmap.ts` 141–158 | confirmed |
| 2 | The hash of `rb` is 32 | 114 → (114·31+98) mod 360 = 32 | confirmed |
| 3 | The issue's grep (`Name = "..."` in `TeamSeedConfiguration.cs`) lists the seeded team names | grep: 0 hits, the seed uses `SeedNames` constants; names resolved from `F1Server.Core/Data/SeedNames.cs`, 195 distinct team names | refuted |
| 4 | Seeded names that start with `rb`: exactly `RB`, `RB '24`, `RB '26`; no other seeded name starts with `rb` or contains it as a word | resolved seed list | confirmed |
| 5 | "No seeded team name falls back to the hash" is far wider than the requested changes: after them 105 of the 195 names still fall back (F2 teams such as ART, Campos, Carlin, DAMS, Hitech, MP Motorsport, Prema, Trident, Virtuosi, Van Amersfoort, Rodin, AIX, Invicta, PHM, Charouz, Russian Time, Pertamina, Arden, BWT; classics Benetton, Brawn, Jordan, Lotus; My Team, Konnersport, APXGP, F1 Generic, F1 Custom Team) | resolved seed list against the extended table | confirmed |
| 6 | Team names reach the app only from the `Team` table, which only the seed fills; no `new TeamEntity` outside the seed | grep `new TeamEntity` (seed and migrations only); `ParticipantsProcessor.cs` 342, `LivePositionsBuilder.cs` 75 | confirmed |
| 7 | `alphatauri`, `racing bulls`, `visa cash app` match no seeded name | resolved seed list | confirmed |
| 8 | Adding `renault`, `racing point`, `toro rosso` changes no other seeded name's colour (no seeded name holds one of them together with another entry) | resolved seed list | confirmed |
| 9 | The demo data uses `RB` and `Red Bull Racing` (and 8 other current teams) | `F1ServerApp/src/demo-data` teamName values | confirmed |
| 10 | `getTeamColor` is called only from `trackmap.ts` (cars and legend) and its spec | grep | confirmed |

## Acceptance criteria

- AC1: `getTeamColor` returns `#6692FF` for `RB`, `RB '24` and `RB '26`: a lower-cased name equal to `rb` or starting
  with `rb ` or `rb'`, checked before the table.
- AC2: `Red Bull Racing`, `Red Bull Racing '26` and `Red Bull 2010` still return `#3671C6`; a name that only contains
  `rb` elsewhere (`Herbert Racing`) does not get `#6692FF` from the RB rule.
- AC3: `Renault`, `Renault 2006` → `#FFF500`; `Racing Point`, `Racing Point 2020` → `#F596C8`; `Toro Rosso` → `#469BFF`.
- AC4: an unknown name still gets a stable `hsl(<n>, 70%, 55%)` colour (existing test, unchanged).
- AC5: every seeded F1 constructor name resolves to a table colour, not `hsl(`: the names starting with Mercedes,
  Ferrari, Red Bull, McLaren, Aston Martin, Alpine, Williams, Alpha Tauri, Alfa Romeo, Sauber, Audi, Haas, Cadillac,
  RB, Renault, Racing Point, Toro Rosso (resolved seed list, *Verified facts* 3).

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `it('AC1: gives the RB team the Racing Bulls color')` | `F1ServerApp/src/app/utils/trackmap.spec.ts` |
| AC2 | `it('AC2: keeps Red Bull Racing apart from RB')` | same |
| AC3 | `it('AC3: uses the colors of the historic teams')` | same |
| AC4 | existing `it('derives a stable color for unknown teams')` | same |
| AC5 | `it('AC5: gives every seeded F1 team a known color')` — a typed list of one name per constructor and year style taken from the resolved seed list (`Mercedes '26`, `Alpha Tauri 2020`, `Alfa Romeo '22`, `Sauber '24`, `Audi '26`, `Cadillac '26`, `Haas 2020`, …, each RB/Renault/Racing Point/Toro Rosso name), each asserted not to start with `hsl(` | same |

## Approach

In `getTeamColor`, after lower-casing: if `name === 'rb' || name.startsWith('rb ') || name.startsWith("rb'")` return
`'#6692FF'`; then the table lookup as today. Add `['renault', '#FFF500']`,
`['racing point', '#F596C8']`, `['toro rosso', '#469BFF']` to `teamColors`. The legend shows the same colour as the
dot, no layout change.

Early draft PR: no — a frontend-only change that CI's normal run covers

## Options considered

- Remove the table entries that never match (`alphatauri`, `racing bulls`, `visa cash app`; issue item 5): lost —
  harmless, they keep a future seed name (the game's current RB naming) coloured, and the diff stays smaller.
- Word-boundary regex for the whole table (`\brb\b`): lost — changes the matching of every entry for one short name;
  the issue asks for the narrow exact/prefix rule.
- Colours for all 195 seeded names (the issue's literal "no seeded name falls back"): lost — the Product Manager chose
  option A (F1 constructors only); the other names go to a follow-up issue.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| F1ServerApp | `src/app/utils/trackmap.ts` | RB rule, three table entries |
| F1ServerApp | `src/app/utils/trackmap.spec.ts` | tests AC1–AC3, AC5 |

## Signatures (for the Dev's skeleton)

No API member changes: `TrackMap.getTeamColor(teamName: string): string` keeps its signature; the change is inside it
and in the module-private `teamColors`. Nothing for the skeleton.

## Test files

`F1ServerApp/src/app/utils/trackmap.spec.ts`. Existing test call sites: the `uses the known colors of the teams` test
stays as it is (its inputs are unaffected). Files no unit test can cover: none.

## Areas

none: `docs/areas/live-session.md` line 120 ("a dot in its team color") stays true; no enumeration of teams exists.

## Documentation updates

none: the sweep of `docs/areas/` and `docs/ARCHITECTURE.md` for team colours found only the sentence above; no
changelog file exists (release notes come from the PR label).

## Architecture check

Frontend presentation only; no guarantee of `.squad/project.md` or `docs/ARCHITECTURE.md` is touched.

## Security considerations

- [x] no limits.
- [x] none.

## Decision records

- none: no decision beyond the obvious fix.

## Out of scope / follow-ups

Follow-up issue for the orchestrator to create — title "Track map: colours for F2, classic and other non-F1 seeded
teams"; body: after #701 only the F1 constructors have fixed track map colours, the other seeded names (*Verified
facts* 5: F2 teams, classic teams, My Team, Konnersport, APXGP, F1 Generic, F1 Custom Team) still get the hash colour
of `getTeamColor`; decide colours for them, or a deliberate hash fallback, without a clash with the F1 colours.
