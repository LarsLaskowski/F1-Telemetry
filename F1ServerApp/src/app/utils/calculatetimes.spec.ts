import { CalculateTimes } from './calculatetimes';

describe('CalculateTimes', () =>
{
  // AC9: the sign comes first, then the format of the absolute value; positive and zero values keep their format
  it('formats a negative difference with a minus sign', () =>
  {
    expect(CalculateTimes.matchTimeDiffOutput(-1500)).toBe('-01.500');
    expect(CalculateTimes.matchTimeDiffOutput(-61500)).toBe('-01:01.500');
    expect(CalculateTimes.matchTimeDiffOutput(1500)).toBe('+01.500');
    expect(CalculateTimes.matchTimeDiffOutput(61500)).toBe('+01:01.500');
    expect(CalculateTimes.matchTimeDiffOutput(0)).toBe('00.000');
  });
});
