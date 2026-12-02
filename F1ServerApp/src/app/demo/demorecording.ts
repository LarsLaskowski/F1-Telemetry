import { SessionLiveViewApiData } from '../data/livesessiondata_api';

// Car data that does not change during the recording, stored once instead of in every positions frame
export interface DemoRecordingCar
{
  arrayIndex: number;
  driverName: string;
  teamName: string;
  carNumber: number;
  isPlayer: boolean;
}

// Recorded live positions, every car is stored as [arrayIndex, carPosition, driverStatus, positionX, positionZ]
export interface DemoPositionsFrame
{
  time: number;
  sessionTime: number;
  frameIdentifier: number;
  cars: Array<[number, number, number, number, number]>;
}

// Recorded live session data
export interface DemoSessionFrame
{
  time: number;
  data: SessionLiveViewApiData;
}

// Live session recorded by the demo exporter, the times of the frames are milliseconds since the start of the recording
export interface DemoRecording
{
  sessionDbId: number;
  trackDbId: number;
  gameVersionDbId: number;
  duration: number;
  cars: Array<DemoRecordingCar>;
  positions: Array<DemoPositionsFrame>;
  sessions: Array<DemoSessionFrame>;
}
