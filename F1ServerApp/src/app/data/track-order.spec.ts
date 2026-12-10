import { getTrackOrderForYear, sortByTrackOrder } from './track-order';

// Game track numbers the create dialog offers: Melbourne to Baku (0-20), Hanoi to Losail (25-32) and Madrid (42)
const gameTrackNumbers = new Set<number>([...Array.from({ length: 21 }, (_, number) => number), 25, 26, 27, 28, 29, 30, 31, 32, 42]);

const calendarYears = [2020, 2021, 2022, 2023, 2024, 2025, 2026];

// Creates tracks that carry only their track number
function createTracks(...trackNumbers: number[]): { trackNumber: number }[]
{
  return trackNumbers.map(trackNumber => ({ trackNumber: trackNumber }));
}

// Returns the track numbers of the given tracks
function numbersOf(tracks: { trackNumber: number }[]): number[]
{
  return tracks.map(track => track.trackNumber);
}

describe('track-order', () =>
{
  // Acceptance criterion AC1
  it('AC1: holds game track numbers in every calendar', () =>
  {
    for (const year of calendarYears)
    {
      const calendar = getTrackOrderForYear(year);
      const unknownNumbers = calendar.filter(trackNumber => gameTrackNumbers.has(trackNumber) == false);

      expect(unknownNumbers, `calendar ${year} holds numbers that are no game track numbers`).toEqual([]);
      expect(new Set(calendar).size, `calendar ${year} lists a track twice`).toBe(calendar.length);
    }
  });

  // Acceptance criterion AC3
  it('AC3: orders tracks above 20 by the calendar', () =>
  {
    // 2026 calendar: Melbourne 0, ..., Zandvoort 26, ..., Madrid 42, ..., Las Vegas 31
    const sorted = sortByTrackOrder(createTracks(31, 42, 26, 0), 2026);

    expect(numbersOf(sorted)).toEqual([0, 26, 42, 31]);
  });

  // Acceptance criterion AC3
  it('AC3: keeps tracks outside the calendar after the calendar tracks', () =>
  {
    const sorted = sortByTrackOrder(createTracks(99, 31, 0, 98), 2026);

    expect(numbersOf(sorted)).toEqual([0, 31, 99, 98]);
  });

  // Acceptance criterion AC3
  it('AC3: keeps the stored order without a calendar', () =>
  {
    const sorted = sortByTrackOrder(createTracks(5, 1, 3), 1999);

    expect(numbersOf(sorted)).toEqual([5, 1, 3]);
  });
});
