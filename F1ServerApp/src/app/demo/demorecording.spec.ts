import { DemoPositionsFrame, DemoRecording } from './demorecording';
import recordingJson from '../../demo-data/live/recording.json';

const recording = recordingJson as unknown as DemoRecording;

// Recorded frames are one positions frame about every 100 ms of session time
const frameGap = 100;
const maxGap = 1000;
const spanTolerance = 0.02;

function gapsOf(positions: Array<DemoPositionsFrame>): Array<number>
{
  return positions.slice(1).map((frame, index) => frame.time - positions[index].time);
}

function median(values: Array<number>): number
{
  const sorted = [...values].sort((a, b) => a - b);

  return sorted[Math.floor(sorted.length / 2)];
}

describe('Committed demo recording', () =>
{
  it('AC1: plays the committed recording at the session time', () =>
  {
    const first = recording.positions[0];
    const last = recording.positions[recording.positions.length - 1];
    const playedSeconds = (last.time - first.time) / 1000;
    const sessionSeconds = last.sessionTime - first.sessionTime;

    expect(first.time, 'The first positions frame starts the recording').toBe(0);
    expect(Math.abs(playedSeconds - sessionSeconds), `Played ${playedSeconds} s of ${sessionSeconds} s of session time`).toBeLessThanOrEqual(spanTolerance * sessionSeconds);
  });

  it('AC2: keeps the committed frames about 100 ms apart', () =>
  {
    const gaps = gapsOf(recording.positions);

    expect(Math.min(...gaps), 'The time of the positions frames is strictly increasing').toBeGreaterThan(0);
    expect(median(gaps), 'The median gap between two positions frames').toBeGreaterThanOrEqual(frameGap - 10);
    expect(median(gaps), 'The median gap between two positions frames').toBeLessThanOrEqual(frameGap + 10);
    expect(Math.max(...gaps), 'The largest gap between two positions frames').toBeLessThanOrEqual(maxGap);
    expect(recording.positions.filter(frame => frame.sessionTime <= 0).length, 'Positions frames without a session time').toBe(0);
  });

  it('AC3: starts the session data with the recording', () =>
  {
    const positionTimes = new Set(recording.positions.map(frame => frame.time));
    const sessionTimes = recording.sessions.map(frame => frame.time);
    const last = recording.positions[recording.positions.length - 1];

    expect(sessionTimes[0], 'The first session data frame starts the recording').toBe(0);
    expect(sessionTimes.slice(1).filter((time, index) => time < sessionTimes[index]).length, 'Session data frames with a time before their predecessor').toBe(0);
    expect(sessionTimes.filter(time => positionTimes.has(time) === false).length, 'Session data frames whose time is no positions frame time').toBe(0);
    expect(recording.duration, 'The duration is the last positions frame plus one frame').toBe(last.time + frameGap);
  });
});
