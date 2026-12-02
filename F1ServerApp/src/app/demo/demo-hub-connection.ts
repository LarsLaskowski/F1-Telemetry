import * as signalR from '@microsoft/signalr';

import { DriverStatus } from '../data/enums';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { DemoPositionsFrame, DemoRecording, DemoRecordingCar } from './demorecording';

// Interval in milliseconds between two replay steps, the server sends the live positions at the same rate
const TickInterval = 100;

// Interval in milliseconds between two live session state messages, the server sends them at the same rate
const LiveSessionStateInterval = 1000;

type HubHandler = (...args: never[]) => void;

// Stands in for the SignalR hub connection in the demo and replays a recorded live session in an endless loop
export class DemoHubConnection
{
  public state: signalR.HubConnectionState = signalR.HubConnectionState.Disconnected;

  private readonly handlers = new Map<string, HubHandler[]>();
  private readonly cars = new Map<number, DemoRecordingCar>();
  private recording?: DemoRecording;
  private timerId?: ReturnType<typeof setInterval>;
  private isPositionsSubscribed = false;
  private positionsIndex = -1;
  private sessionsIndex = -1;
  private lastLoopTime = -1;
  private lastLiveSessionStateTime = Number.NEGATIVE_INFINITY;

  constructor(private readonly loadRecording: () => Promise<DemoRecording>)
  {
  }

  public on(methodName: string, handler: HubHandler): void
  {
    const key = methodName.toLowerCase();

    this.handlers.set(key, [...(this.handlers.get(key) ?? []), handler]);
  }

  public off(methodName: string, handler?: HubHandler): void
  {
    const key = methodName.toLowerCase();

    if (handler === undefined)
    {
      this.handlers.delete(key);
    }
    else
    {
      this.handlers.set(key, (this.handlers.get(key) ?? []).filter(registered => registered !== handler));
    }
  }

  // The demo connection is never lost, so the connection state callbacks are not needed
  public onreconnecting(): void
  {
    // Nothing to do
  }

  public onreconnected(): void
  {
    // Nothing to do
  }

  public onclose(): void
  {
    // Nothing to do
  }

  public start(): Promise<void>
  {
    this.state = signalR.HubConnectionState.Connected;

    this.loadRecording().then(recording =>
    {
      this.play(recording);

      const startTime = Date.now();

      this.timerId = setInterval(() => this.tick(Date.now() - startTime), TickInterval);
    })
    .catch(err => console.error('Error while loading the demo recording: ' + err));

    return Promise.resolve();
  }

  public stop(): Promise<void>
  {
    if (this.timerId !== undefined)
    {
      clearInterval(this.timerId);

      this.timerId = undefined;
    }

    this.state = signalR.HubConnectionState.Disconnected;

    return Promise.resolve();
  }

  public invoke(methodName: string): Promise<void>
  {
    if (methodName === 'SubscribeLivePositions')
    {
      this.isPositionsSubscribed = true;
    }
    else if (methodName === 'UnsubscribeLivePositions')
    {
      this.isPositionsSubscribed = false;
    }

    return Promise.resolve();
  }

  // Uses the recording for the replay and sends its first frames
  public play(recording: DemoRecording): void
  {
    this.recording = recording;
    this.positionsIndex = -1;
    this.sessionsIndex = -1;
    this.lastLoopTime = -1;
    this.lastLiveSessionStateTime = Number.NEGATIVE_INFINITY;

    this.cars.clear();
    recording.cars.forEach(car => this.cars.set(car.arrayIndex, car));

    this.tick(0);
  }

  // Sends the frames of the recording that became due up to the elapsed milliseconds since the start of the replay
  public tick(elapsed: number): void
  {
    const recording = this.recording;

    if (recording === undefined || recording.duration <= 0)
    {
      return;
    }

    const loopTime = elapsed % recording.duration;

    // The recording starts again from the beginning
    if (loopTime < this.lastLoopTime)
    {
      this.positionsIndex = -1;
      this.sessionsIndex = -1;
    }

    this.lastLoopTime = loopTime;

    if (elapsed - this.lastLiveSessionStateTime >= LiveSessionStateInterval)
    {
      this.lastLiveSessionStateTime = elapsed;

      this.emit('islivesession', true, recording.sessionDbId);
    }

    const sessionsIndex = this.findFrameIndex(recording.sessions, this.sessionsIndex, loopTime);

    if (sessionsIndex !== this.sessionsIndex)
    {
      this.sessionsIndex = sessionsIndex;

      this.emit('livesessiondataupdated', recording.sessions[sessionsIndex].data);
    }

    const positionsIndex = this.findFrameIndex(recording.positions, this.positionsIndex, loopTime);

    if (positionsIndex !== this.positionsIndex)
    {
      this.positionsIndex = positionsIndex;

      if (this.isPositionsSubscribed)
      {
        this.emit('livepositionsupdated', this.toLivePositions(recording, recording.positions[positionsIndex]));
      }
    }
  }

  // Index of the last frame that is due at the loop time, starting the search at the current index
  private findFrameIndex(frames: Array<{ time: number }>, currentIndex: number, loopTime: number): number
  {
    let index = currentIndex;

    while (index + 1 < frames.length && frames[index + 1].time <= loopTime)
    {
      index++;
    }

    return index;
  }

  private toLivePositions(recording: DemoRecording, frame: DemoPositionsFrame): LivePositionsApiData
  {
    return {
      sessionDbId: recording.sessionDbId,
      trackDbId: recording.trackDbId,
      gameVersionDbId: recording.gameVersionDbId,
      sessionTime: frame.sessionTime,
      frameIdentifier: frame.frameIdentifier,
      cars: frame.cars.map(([arrayIndex, carPosition, driverStatus, positionX, positionZ]) =>
      {
        const car = this.cars.get(arrayIndex);

        return {
          arrayIndex: arrayIndex,
          driverName: car?.driverName ?? '',
          teamName: car?.teamName ?? '',
          carNumber: car?.carNumber ?? 0,
          carPosition: carPosition,
          driverStatus: driverStatus as DriverStatus,
          isPlayer: car?.isPlayer ?? false,
          positionX: positionX,
          positionZ: positionZ
        };
      })
    };
  }

  private emit(methodName: string, ...args: unknown[]): void
  {
    (this.handlers.get(methodName) ?? []).forEach(handler => (handler as (...handlerArgs: unknown[]) => void)(...args));
  }
}
