// Single source of truth for the per-year track calendar order, shared by
// ChampionshipsComponent (sortTracks) and CreateChampionshipComponent (adjustTracks).
// Values are game track numbers (the track number of the game's telemetry, stored as TrackEntity.TrackNumber):
// ChampionshipTrackViewData.trackNumber and TrackData.index.
const TRACK_ORDER_BY_YEAR: ReadonlyMap<number, readonly number[]> = new Map<number, readonly number[]>(
[
  [ 2020, [ 0, 3, 25, 2, 26, 4, 5, 20, 6, 1, 17, 7, 9, 10, 11, 12, 18, 13, 15, 19, 16, 14 ] ],
  [ 2021, [ 3, 27, 28, 4, 5, 20, 1, 17, 7, 9, 10, 26, 18, 15, 19, 16, 32, 29, 14 ] ],
  [ 2022, [ 3, 29, 0, 27, 30, 4, 5, 20, 6, 7, 17, 9, 10, 26, 11, 12, 13, 15, 19, 16, 14 ] ],
  [ 2023, [ 3, 29, 0, 20, 30, 27, 5, 4, 6, 17, 7, 9, 10, 26, 11, 12, 13, 32, 15, 19, 16, 31, 14 ] ],
  [ 2024, [ 3, 29, 0, 13, 2, 30, 27, 5, 6, 4, 17, 7, 9, 10, 26, 11, 20, 12, 15, 19, 16, 31, 32, 14 ] ],
  [ 2025, [ 0, 2, 13, 3, 29, 30, 27, 5, 4, 6, 17, 7, 10, 9, 26, 11, 20, 12, 15, 19, 16, 31, 32, 14 ] ],
  [ 2026, [ 0, 2, 13, 3, 29, 30, 6, 5, 4, 17, 7, 10, 9, 26, 11, 42, 20, 12, 15, 19, 16, 31, 32, 14 ] ]
]);

/**
 * Returns the track calendar order (track numbers, in race order) for a given F1 game year.
 * Returns an empty array when no order is defined for the year.
 */
export function getTrackOrderForYear(gameVersionYear: number): readonly number[]
{
  return TRACK_ORDER_BY_YEAR.get(gameVersionYear) ?? [];
}

/**
 * Extracts the numeric game year from a game version string, e.g. "F1 2020" -> 2020.
 * Returns undefined when no year can be parsed from the given string.
 */
export function parseGameVersionYear(gameVersion: string): number | undefined
{
  const match = gameVersion.match(/(\d{4})/);

  return match ? Number(match[1]) : undefined;
}

/**
 * Sorts the given tracks: the tracks of the calendar of the game year in calendar order, then the others in their given order.
 */
export function sortByTrackOrder<T extends { trackNumber: number }>(tracks: readonly T[], gameVersionYear: number): T[]
{
  const calendar = getTrackOrderForYear(gameVersionYear);
  const inCalendar: T[] = [];
  const others: T[] = [];

  tracks.forEach(track =>
  {
    if (calendar.includes(track.trackNumber))
    {
      inCalendar.push(track);
    }
    else
    {
      others.push(track);
    }
  });

  inCalendar.sort((first, second) => calendar.indexOf(first.trackNumber) - calendar.indexOf(second.trackNumber));

  return [...inCalendar, ...others];
}
