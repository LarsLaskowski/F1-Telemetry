import { ClassificationKind, matchClassificationKind, SessionType } from './enums';

describe('matchClassificationKind', () =>
{
  // AC7: session type -> classification kind, 99 is a value no enum member names
  const cases: [number, ClassificationKind][] =
  [
    [0, ClassificationKind.Practice],
    [1, ClassificationKind.Practice],
    [2, ClassificationKind.Practice],
    [3, ClassificationKind.Practice],
    [4, ClassificationKind.Practice],
    [5, ClassificationKind.Qualifying],
    [6, ClassificationKind.Qualifying],
    [7, ClassificationKind.Qualifying],
    [8, ClassificationKind.Qualifying],
    [9, ClassificationKind.Qualifying],
    [10, ClassificationKind.Race],
    [11, ClassificationKind.Race],
    [12, ClassificationKind.Race],
    [13, ClassificationKind.Practice],
    [14, ClassificationKind.Qualifying],
    [15, ClassificationKind.Qualifying],
    [16, ClassificationKind.Qualifying],
    [17, ClassificationKind.Qualifying],
    [18, ClassificationKind.Qualifying],
    [100, ClassificationKind.Race],
    [99, ClassificationKind.Practice]
  ];

  // Kind of a raw session type
  function kindOf(sessionType: number): ClassificationKind
  {
    return matchClassificationKind(sessionType as SessionType);
  }

  // AC7
  it('AC7: maps every session type to its classification kind', () =>
  {
    const actual = cases.map(([sessionType]) => kindOf(sessionType));
    const expected = cases.map(([, kind]) => kind);

    expect(actual).toEqual(expected);
  });
});
