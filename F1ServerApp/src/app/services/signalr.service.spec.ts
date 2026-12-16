import * as signalR from '@microsoft/signalr';

import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { LoggerService } from './logger.service';
import { SignalrService } from './signalr.service';

// Hub connection recording the invoked hub methods and calling the registered client methods on request
class FakeHubConnection
{
  public state: signalR.HubConnectionState = signalR.HubConnectionState.Disconnected;
  public readonly invoked: string[] = [];
  public startCalls = 0;
  public stopCalls = 0;

  // Result of the next start calls in order ('resolve' when empty): 'pending' stays open until stop() rejects it
  public readonly startResults: Array<'resolve' | 'reject' | 'pending'> = [];
  private readonly pendingRejects: Array<(reason: Error) => void> = [];
  private readonly handlers = new Map<string, (...args: unknown[]) => void>();
  private reconnectedHandler?: () => void;

  public on(method: string, handler: (...args: unknown[]) => void): void
  {
    this.handlers.set(method, handler);
  }

  public off(method: string): void
  {
    this.handlers.delete(method);
  }

  public onreconnecting(): void
  {
    // Not needed by the tests
  }

  public onreconnected(handler: () => void): void
  {
    this.reconnectedHandler = handler;
  }

  public onclose(): void
  {
    // Not needed by the tests
  }

  public start(): Promise<void>
  {
    this.startCalls++;

    const result = this.startResults.shift() ?? 'resolve';

    if (result === 'reject')
    {
      this.state = signalR.HubConnectionState.Disconnected;

      return Promise.reject(new Error('Failed to start'));
    }

    if (result === 'pending')
    {
      return new Promise<void>((_resolve, reject) => this.pendingRejects.push(reject));
    }

    this.state = signalR.HubConnectionState.Connected;

    return Promise.resolve();
  }

  public stop(): Promise<void>
  {
    this.stopCalls++;
    this.state = signalR.HubConnectionState.Disconnected;

    this.pendingRejects.splice(0).forEach(reject => reject(new Error('Stopped during start')));

    return Promise.resolve();
  }

  public invoke(method: string): Promise<void>
  {
    this.invoked.push(method);

    return Promise.resolve();
  }

  public receive(method: string, ...args: unknown[]): void
  {
    this.handlers.get(method)?.(...args);
  }

  public reconnect(): void
  {
    this.state = signalR.HubConnectionState.Connected;
    this.reconnectedHandler?.();
  }
}

// SignalR service using the fake connection
class TestSignalrService extends SignalrService
{
  public readonly connection = new FakeHubConnection();
  public createCalls = 0;

  protected override createConnection(): signalR.HubConnection
  {
    this.createCalls++;

    return this.connection as unknown as signalR.HubConnection;
  }
}

const snapshot: LivePositionsApiData = { sessionDbId: 1, trackDbId: 2, gameVersionDbId: 3, sessionTime: 4, frameIdentifier: 5, cars: [] };

describe('SignalrService live positions', () =>
{
  let service: TestSignalrService;
  let received: Array<LivePositionsApiData | null>;

  beforeEach(async () =>
  {
    service = new TestSignalrService(new LoggerService());
    received = [];

    service.livePositions$.subscribe(livePositions => received.push(livePositions));
    service.startConnection('http://localhost/');

    await Promise.resolve();
  });

  it('subscribes to the live positions with the first subscriber', () =>
  {
    service.subscribeLivePositions();
    service.subscribeLivePositions();

    expect(service.connection.invoked).toEqual(['SubscribeLivePositions']);
  });

  it('forwards the snapshots only while subscribed', () =>
  {
    service.connection.receive('livepositionsupdated', snapshot);
    service.subscribeLivePositions();
    service.connection.receive('livepositionsupdated', snapshot);

    expect(received).toEqual([null, snapshot]);
  });

  // Acceptance criterion AC8
  it('forwards a cleared snapshot as null', () =>
  {
    service.subscribeLivePositions();
    service.connection.receive('livepositionsupdated', snapshot);
    service.connection.receive('livepositionsupdated', null);

    expect(received).toEqual([null, snapshot, null]);
  });

  it('unsubscribes and clears the snapshot when the last subscriber left', () =>
  {
    service.subscribeLivePositions();
    service.subscribeLivePositions();
    service.connection.receive('livepositionsupdated', snapshot);

    service.unsubscribeLivePositions();

    expect(service.connection.invoked).toEqual(['SubscribeLivePositions']);

    service.unsubscribeLivePositions();
    service.unsubscribeLivePositions();

    expect(service.connection.invoked).toEqual(['SubscribeLivePositions', 'UnsubscribeLivePositions']);
    expect(received).toEqual([null, snapshot, null]);
  });

  it('subscribes again after a reconnect', () =>
  {
    service.subscribeLivePositions();
    service.connection.reconnect();

    expect(service.connection.invoked).toEqual(['SubscribeLivePositions', 'SubscribeLivePositions']);
  });

  it('subscribes once the connection is established', async () =>
  {
    const lateService = new TestSignalrService(new LoggerService());

    lateService.subscribeLivePositions();
    lateService.startConnection('http://localhost/');

    expect(lateService.connection.invoked).toEqual([]);

    await Promise.resolve();

    expect(lateService.connection.invoked).toEqual(['SubscribeLivePositions']);
  });
});

describe('SignalrService initial start', () =>
{
  const firstRetryDelay = 5000;
  const retryDelay = 15000;
  let service: TestSignalrService;

  beforeEach(() =>
  {
    vi.useFakeTimers();
    vi.spyOn(console, 'error').mockImplementation(() => undefined);

    service = new TestSignalrService(new LoggerService());
  });

  afterEach(() =>
  {
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  // Acceptance criterion AC4
  it('retries a failed first start after the first retry delay', async () =>
  {
    service.connection.startResults.push('reject');
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(firstRetryDelay - 1);

    expect(service.connection.startCalls).toBe(1);

    await vi.advanceTimersByTimeAsync(1);

    expect(service.connection.startCalls).toBe(2);
  });

  // Acceptance criterion AC4
  it('retries further failed starts after the retry delay', async () =>
  {
    service.connection.startResults.push('reject', 'reject', 'reject');
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(firstRetryDelay);

    expect(service.connection.startCalls).toBe(2);

    await vi.advanceTimersByTimeAsync(retryDelay - 1);

    expect(service.connection.startCalls).toBe(2);

    await vi.advanceTimersByTimeAsync(1);

    expect(service.connection.startCalls).toBe(3);

    await vi.advanceTimersByTimeAsync(retryDelay - 1);

    expect(service.connection.startCalls).toBe(3);

    await vi.advanceTimersByTimeAsync(1);

    expect(service.connection.startCalls).toBe(4);
    expect(service.connection.state).toBe(signalR.HubConnectionState.Connected);
  });

  // Acceptance criterion AC4
  it('joins the live positions after a retried start', async () =>
  {
    const connected: boolean[] = [];

    service.hubConnected$.subscribe(value => connected.push(value));
    service.connection.startResults.push('reject');
    service.subscribeLivePositions();
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    expect(service.connection.invoked).toEqual([]);
    expect(connected).toEqual([false]);

    await vi.advanceTimersByTimeAsync(firstRetryDelay);

    expect(connected).toEqual([false, true]);
    expect(service.connection.invoked).toEqual(['SubscribeLivePositions']);
  });

  // Acceptance criterion AC5
  it('creates one connection when started twice during a pending retry', async () =>
  {
    service.connection.startResults.push('reject');
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    expect(service.createCalls).toBe(1);
    expect(service.connection.startCalls).toBe(1);
    expect(vi.getTimerCount()).toBe(1);
  });

  // Acceptance criterion AC5
  it('creates one connection when started twice after a successful start', async () =>
  {
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    expect(service.createCalls).toBe(1);
    expect(service.connection.startCalls).toBe(1);
    expect(vi.getTimerCount()).toBe(0);
  });

  // Acceptance criterion AC7
  it('schedules no retry after a successful first start', async () =>
  {
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    expect(vi.getTimerCount()).toBe(0);

    await vi.advanceTimersByTimeAsync(firstRetryDelay + retryDelay);

    expect(service.connection.startCalls).toBe(1);
  });

  // Acceptance criterion AC6
  it('clears the pending retry when the connection is stopped', async () =>
  {
    service.connection.startResults.push('reject');
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    expect(vi.getTimerCount()).toBe(1);

    await service.stopConnection();

    expect(vi.getTimerCount()).toBe(0);
    expect(service.connection.stopCalls).toBe(1);

    await vi.advanceTimersByTimeAsync(firstRetryDelay + retryDelay);

    expect(service.connection.startCalls).toBe(1);
  });

  // Acceptance criterion AC6
  it('schedules no retry for a start rejected after the stop', async () =>
  {
    service.connection.startResults.push('pending');
    service.startConnection('http://localhost/');
    await vi.advanceTimersByTimeAsync(0);

    await service.stopConnection();
    await vi.advanceTimersByTimeAsync(0);

    expect(vi.getTimerCount()).toBe(0);

    await vi.advanceTimersByTimeAsync(firstRetryDelay + retryDelay);

    expect(service.connection.startCalls).toBe(1);
  });
});
