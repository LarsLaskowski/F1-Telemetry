# Plan: Tracks page requests a track outline only for tracks that have one

Source: Issue #697
Tier: standard — the track list contract gains a field and the Tracks page changes which requests it sends; no
security control is created, changed or removed.
Security areas touched: none

## Problem / root cause

`TrackViewData.setTrackApiData` (`F1ServerApp/src/app/data/trackviewdata.ts`, the `if (this.trackId > 0)` branch)
calls `loadShape` for every shown track, because the track list (`TrackViewData` DTO, filled by
`TrackService.GetTracksAsync`) does not say whether a learned outline exists. Every track without one costs a
`GET api/tracks/track/{id}/shape` that answers `404`, on the server a database context, one query
(`GetLatestTrackShapeAsync`) and two information log lines (`TracksControllerLog` events 7 and 6).

The issue's second complaint, that `tracks.component.ts` creates per-track data (and requests laps and shapes) before
the filter, no longer holds: #768 (`7aa8dfc`, after the issue's reference commit `e64a2da`) filters first.

## Verified facts

| # | Claim | Evidence | Status |
| - | ----- | -------- | ------ |
| 1 | `setTrackApiData` requests the shape for every track with `trackId > 0` | `trackviewdata.ts`, `loadShape(this.httpClient, onUpdate)` inside `if (this.trackId > 0)` | confirmed |
| 2 | `loadTracks` calls `setTrackApiData` for every track, then filters | `tracks.component.ts`: `result.filter(...)` builds `shownApiData` before `setTrackApiData`; pinned by `tracks.component.spec.ts` 'AC5: loads laps and shapes only for shown tracks'; changed in #768 | refuted |
| 3 | 36 failed requests in the public demo with the default switch | Demo `tracks.json`: only track 11 has `hasSession: true`, so the default view sends one shape request (200); the 36 `404`s come only with the switch off | refuted |
| 4 | A shape request for a track without outline costs a context, one query and two information logs | `TracksController.GetLatestTrackShape`, `TrackService.GetLatestTrackShapeAsync` (first query returns no ids, so no second or third), `TracksControllerLog` `LoadingLatestTrackShape`/`TrackShapeLoaded` at `Information` | confirmed |
| 5 | `GetTracksAsync` today runs two queries: the distinct session track ids, then the track list with the session count as a correlated subquery | `TrackService.GetTracksAsync` | confirmed |
| 6 | A track has a shape of the latest-shape endpoint exactly when a `TrackShapes` row with its `TrackId` exists | `GetLatestTrackShapeAsync`: any row yields a `latestGameVersionId` that matches a row; unique index `(TrackId, GameVersionId)` on `TrackShapeEntity` | confirmed |
| 7 | `GetTrackAsync` already leaves `HasSession`, `Sessions` and `ReferenceLapTime` at their defaults | `TrackService.GetTrackAsync`; demo `tracks/track/11.json` has `"hasSession":false,"sessions":0` for the track with sessions | confirmed |
| 8 | The single-track response's only frontend reader uses no session or shape field | `championshipviewdata.ts` line 120 reads `api/tracks/track/{id}` as `TrackViewApiData` and uses no session or shape field | confirmed |
| 9 | Only track 11 has a demo outline | `F1ServerApp/src/demo-data/api/tracks/track/11/shape.json` is the only `shape.json`; `tracks.json` has 37 entries in one line without a trailing newline | confirmed |
| 10 | `TrackViewApiData` object literals outside the changed files | `tracks.component.spec.ts` (`createTrack`), `trackviewdata.spec.ts`, `championshipviewdata.spec.ts` (`trackApiData`) | confirmed |
| 11 | Tests share one in-memory database without foreign keys; `ControllerTestData.AddTrack()` and `TrackShapeTestData.StoreTestShape(trackDbId, gameVersionDbId)` exist | `docs/UNIT_TESTS.md` *Testing against the database*; `F1Server.Tests/WebApi/Controllers/ControllerTestData.cs`, `F1Server.Tests/Data/TrackShapeTestData.cs` | confirmed |
| 12 | The demo exporter saves `tracks/track/{id}/shape` for every track and skips a `404` | `F1ServerApp/demo/export-demo-data.mjs`, `save` writes only when `result.found` | confirmed |

## Acceptance criteria

- AC1: `GET api/Tracks` returns `hasShape` for every track: `true` when at least one shape of any game version is
  stored for the track, otherwise `false`.
- AC2: `TrackService.GetTracksAsync` loads the shape information with one query, so it runs a constant number of
  queries (three) whatever the number of tracks and shapes; `GET api/Tracks/Track/{trackId}` leaves `hasShape` at
  `false`.
- AC3: The Tracks page requests `api/tracks/track/{id}/shape` exactly for the shown tracks whose `hasShape` is
  `true`; it still requests no data for tracks the switch hides, on opening and after each switch change.
- AC4: `TrackViewData.setTrackApiData` sends no shape request for a track with `hasShape` `false` and keeps its stored
  image; with `hasShape` `true` it sends exactly one; the fastest-lap request is sent in both cases.
- AC5: The C# DTO property `HasShape` and the TypeScript field `hasShape` match (camel-case JSON).
- AC6: The demo's `tracks.json` carries `"hasShape": true` for track 11 and `false` for the other 36 tracks, so the
  demo sends no shape request that answers `404`.

## Tests per criterion

| AC | Test(s) | Test file |
| -- | ------- | --------- |
| AC1 | `TrackServiceGetTracksAsyncTrackWithStoredShapeHasShape`, `TrackServiceGetTracksAsyncTrackWithoutShapeHasNoShape` | `F1Server.Tests/Service/TrackServiceTests.cs` |
| AC2 | check: the Reviewer reads `GetTracksAsync` in step 8 — three awaited queries, none in a loop, the shape ids by one `Distinct` query (the in-memory provider issues no SQL to count) | — |
| AC3 | 'AC3: requests outlines only for shown tracks with a learned outline'; the existing 'AC5: loads laps and shapes only for shown tracks' (adapted, see *Test files*) | `F1ServerApp/src/app/tracks/tracks.component.spec.ts` |
| AC4 | 'AC4: requests no outline for a track without a learned outline'; the existing 'shows the learned outline of the most recent game version' (adapted) | `F1ServerApp/src/app/data/trackviewdata.spec.ts` |
| AC5 | check: the Reviewer compares `TrackViewData.HasShape` with `TrackViewApiData.hasShape` in step 8; the AC1 tests and the AC3/AC4 specs use the names | — |
| AC6 | check: the Dev runs, after the edit, a one-off comparison of every entry's `hasShape` in `F1ServerApp/src/demo-data/api/tracks.json` with the existence of `tracks/track/{trackId}/shape.json` (all 37 match), and *Frontend test* passes with `demo-api.interceptor.spec.ts` | — |

The C# tests carry `[TestCategory("AC1")]`; each test adds its own tracks with `ControllerTestData.AddTrack()` and
stores the shape with `TrackShapeTestData.StoreTestShape`, and finds its entries by `TrackId` (the database is
shared). The Vitest names carry the id as prefix, as the existing specs do. The Tester runs *Frontend test* from
`F1ServerApp/` (outside the .NET gates) besides the .NET *Test*.

## Approach

Early draft PR: no

Backend:

- `TrackViewData.HasShape` (after `HasSession`, so the JSON order matches): XML summary says it is filled only in the
  track list.
- `TrackService.GetTracksAsync`: a new private static helper `LoadTrackIdsWithShapeAsync(RepositoryFactory dbFactory)`
  returns `Task<List<long>>` — `GetRepository<TrackShapeRepository>()?.GetQuery()`, then
  `.Select(s => s.TrackId).Distinct().ToListAsync().ConfigureAwait(false)`, `[]` when the repository is missing — and
  the projection sets `HasShape = trackIdsWithShape.Contains(obj.Id)`. The helper keeps `GetTracksAsync` at its
  current length (RH2008/RH2009 are `suggestion` and reported in a changed file) and needs no null check in the
  projection. `Contains` on a local list is the translation `HasSession` already uses on all three providers.
- `GetTrackAsync`: XML summary adds that the list-only fields (`HasSession`, `Sessions`, `ReferenceLapTime`,
  `HasShape`) keep their defaults; no code change.

Frontend:

- `trackviewdata_api.ts`: `hasShape: boolean` after `hasSession`.
- `trackviewdata.ts`: `loadShape` only when `trackData.hasShape` is true; the fastest-lap request and `imagePath`
  stay unconditional inside `trackId > 0`. No new field on `TrackViewData` (the template reads `shape`).
- `tracks.component.ts`: no change (fact 2).

Demo data: `tracks.json` edited by a one-off script, not committed, that inserts `"hasShape"` after `"hasSession"`
in each entry and writes the file compact on one line without trailing newline, as it is now; no re-export.

No new user-visible output.

## Options considered

1. **`hasShape` in the list, shape track ids by one distinct query (chosen)** — as the issue asks, built like
   `HasSession`.
2. **`HasShape` as a correlated `Any` subquery in the track projection, like `Sessions`** — one round trip fewer; lost
   because the issue prescribes the distinct-id load and both are constant in the number of tracks; the difference is
   one query against a table of at most tracks × game versions rows.
3. **Answer `200` with an empty array (or `204`) instead of `404` for a missing shape** — lost: one request per track
   and its database work remain, and the documented `404` contract (`track-shapes.md`) serves the live map.
4. **Fill `HasShape` in `GetTrackAsync` too** — lost: no reader, one more query per championship track, and the
   single-track response already leaves the other list fields at their defaults (fact 7).
5. **One endpoint returning all latest outlines** — lost: large payloads (track 11's outline file is 146 KB) for
   tracks the switch hides.

## Affected projects and types

| Project | Type / file | Change |
| ------- | ----------- | ------ |
| `F1Server.Data` | `ViewData/TrackViewData.cs` | `HasShape` property |
| `F1Server.Service` | `Tracks/TrackService.cs` | `GetTracksAsync` sets `HasShape`, private helper, `GetTrackAsync` summary |
| `F1ServerApp` | `src/app/data/trackviewdata_api.ts`, `src/app/data/trackviewdata.ts` | field, conditional `loadShape` |
| `F1ServerApp` | `src/demo-data/api/tracks.json` | `hasShape` per track |

## Signatures (for the Dev's skeleton)

- `public bool HasShape { get; set; }` in `F1Server.Data.ViewData.TrackViewData`, summary "Flag a learned shape of
  any game version exists, filled only in the track list".

The private helper and the TypeScript field are described in *Approach*; the skeleton adds only the property (its
default `false` lets the AC1 tests compile and the first one fail).

## Test files

- `F1Server.Tests/Service/TrackServiceTests.cs` (new)
- `F1ServerApp/src/app/tracks/tracks.component.spec.ts`
- `F1ServerApp/src/app/data/trackviewdata.spec.ts`

Existing test code that the new required field affects, adapted by the Tester in step 5:

- `tracks.component.spec.ts`: `createTrack` takes `hasShape`; `withSessions` and `withoutSessions` get `true`, so the
  existing 'AC5: loads laps and shapes only for shown tracks' still fails if the filter came after the loading; the
  new AC3 test adds a shown track with `hasShape` `false`.
- `trackviewdata.spec.ts`: `trackApiData` gets `hasShape: true` (its three tests expect the shape request); the AC4
  test sets up its own track with `false`.
- `championshipviewdata.spec.ts`: `trackApiData` gets `hasShape: false`.

Files of the change no unit test can cover: none (`tracks.json` is data, checked under AC6).

## Areas

- `docs/areas/track-shapes.md` (+20 words): the `GET api/Tracks` entry lists `hasShape` (at least one stored shape of
  any game version); the `GET api/Tracks/Track/{trackId}` entry keeps naming its three fields.
- `docs/areas/web-app.md` (+8 words): *Tracks*: outlines are requested only for the shown tracks the list marks as
  having one.

## Documentation updates

- The two area documents above, by the Dev.
- `docs/ARCHITECTURE.md`, `README.md`, `F1ServerApp/README.md`: no change (swept for the track list, `hasSession` and
  shape endpoints; none enumerates the list's fields).

## Architecture check

Controller unchanged and thin; the new read goes through `RepositoryFactory`/`TrackShapeRepository`; no schema
change, so the multi-database guarantee holds; the `Data`/`ViewData` contract change touches its TypeScript model,
specs and demo data (`.squad/project.md`, *Integration surface*). No guarantee is touched.

## Security considerations

- [x] No limits.
- [x] No new exception reaches a user: the field adds no failure path; an anonymous client learns only what the
  public shape endpoint already tells it.

## Decision records

- none: the issue prescribes the fix; no guarantee or architecture is touched.

## Out of scope / follow-ups

- The demo exporter still asks for every track's shape and skips the `404`s (fact 12); it runs by hand against a
  server, so no change.
