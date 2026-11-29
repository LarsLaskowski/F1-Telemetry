import { DriverStatus } from './enums';

// Live position of one car in the world coordinates of the game, X and Z span the ground plane of the track
export interface LiveCarPositionApiData
{
  arrayIndex: number;
  driverName: string;
  teamName: string;
  carNumber: number;
  carPosition: number;
  driverStatus: DriverStatus;
  isPlayer: boolean;
  positionX: number;
  positionZ: number;
}

// Snapshot of the live positions of all cars, sent about 10 times per second by the SignalR hub
export interface LivePositionsApiData
{
  sessionDbId: number;
  trackDbId: number;
  gameVersionDbId: number;
  sessionTime: number;
  frameIdentifier: number;
  cars: Array<LiveCarPositionApiData>;
}
