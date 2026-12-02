import { SessionLiveViewApiData } from '../data/livesessiondata_api';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { DemoHubConnection } from './demo-hub-connection';
import { DemoRecording } from './demorecording';

function createSessionData(sessionTimeLeft: number): SessionLiveViewApiData
{
  return {
    dbId: 7, sessionGameId: 1, isFinished: false, currentCarsOnTrack: 1, sessionType: 10, sessionDuration: 600, sessionTimeLeft: sessionTimeLeft,
    airTemperature: 20, trackTemperature: 30, isSafetyCar: false, weather: 0, fastestSector1: 0, fastestSector1Driver: 0, fastestSector2: 0,
    fastestSector2Driver: 0, fastestSector3: 0, fastestSector3Driver: 0, fastestLap: 0, fastestLapDriver: 0, drivers: [], timeTable: []
  };
}

const recording: DemoRecording =
{
  sessionDbId: 7,
  trackDbId: 3,
  gameVersionDbId: 2,
  duration: 300,
  cars: [{ arrayIndex: 0, driverName: 'Demo Driver', teamName: 'Ferrari', carNumber: 16, isPlayer: true }],
  positions:
  [
    { time: 0, sessionTime: 10, frameIdentifier: 100, cars: [[0, 1, 4, 1.5, -2.5]] },
    { time: 100, sessionTime: 10.1, frameIdentifier: 106, cars: [[0, 1, 4, 2.5, -3.5]] },
    { time: 200, sessionTime: 10.2, frameIdentifier: 112, cars: [[0, 1, 4, 3.5, -4.5]] }
  ],
  sessions: [{ time: 0, data: createSessionData(600) }, { time: 200, data: createSessionData(599) }]
};

describe('DemoHubConnection', () =>
{
  let connection: DemoHubConnection;
  let positions: LivePositionsApiData[];
  let sessions: SessionLiveViewApiData[];
  let liveStates: Array<[boolean, number]>;

  beforeEach(async () =>
  {
    connection = new DemoHubConnection(() => Promise.resolve(recording));
    positions = [];
    sessions = [];
    liveStates = [];

    connection.on('livepositionsupdated', (data: LivePositionsApiData) => positions.push(data));
    connection.on('livesessiondataupdated', (data: SessionLiveViewApiData) => sessions.push(data));
    connection.on('islivesession', (isLiveSession: boolean, liveSessionId: number) => liveStates.push([isLiveSession, liveSessionId]));

    await connection.invoke('SubscribeLivePositions');

    connection.play(recording);
  });

  it('sends the first frames when the replay starts', () =>
  {
    expect(liveStates).toEqual([[true, 7]]);
    expect(sessions.map(data => data.sessionTimeLeft)).toEqual([600]);
    expect(positions.map(data => data.frameIdentifier)).toEqual([100]);
  });

  it('expands the recorded car positions', () =>
  {
    expect(positions[0]).toEqual(
    {
      sessionDbId: 7,
      trackDbId: 3,
      gameVersionDbId: 2,
      sessionTime: 10,
      frameIdentifier: 100,
      cars: [{ arrayIndex: 0, driverName: 'Demo Driver', teamName: 'Ferrari', carNumber: 16, carPosition: 1, driverStatus: 4, isPlayer: true, positionX: 1.5, positionZ: -2.5 }]
    });
  });

  it('sends the frames that became due', () =>
  {
    connection.tick(150);
    connection.tick(250);

    expect(positions.map(data => data.frameIdentifier)).toEqual([100, 106, 112]);
    expect(sessions.map(data => data.sessionTimeLeft)).toEqual([600, 599]);
  });

  it('starts again from the beginning after the end of the recording', () =>
  {
    connection.tick(250);
    connection.tick(310);

    expect(positions.map(data => data.frameIdentifier)).toEqual([100, 112, 100]);
    expect(sessions.map(data => data.sessionTimeLeft)).toEqual([600, 599, 600]);
  });

  it('sends no positions without a subscription', () =>
  {
    connection.invoke('UnsubscribeLivePositions');
    connection.tick(250);

    expect(positions.map(data => data.frameIdentifier)).toEqual([100]);
  });

  it('sends the live session state every second', () =>
  {
    connection.tick(500);
    connection.tick(1000);

    expect(liveStates).toEqual([[true, 7], [true, 7]]);
  });

  it('stops calling removed handlers', () =>
  {
    const handler = vi.fn();

    connection.on('livesessiondataupdated', handler);
    connection.off('livesessiondataupdated', handler);
    connection.tick(250);

    expect(handler).not.toHaveBeenCalled();
  });
});
