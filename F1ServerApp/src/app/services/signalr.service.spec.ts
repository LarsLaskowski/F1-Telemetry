import * as signalR from '@microsoft/signalr';

import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { LoggerService } from './logger.service';
import { SignalrService } from './signalr.service';

// Hub connection recording the invoked hub methods and calling the registered client methods on request
class FakeHubConnection
{
  public state: signalR.HubConnectionState = signalR.HubConnectionState.Disconnected;
  public readonly invoked: string[] = [];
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
    this.state = signalR.HubConnectionState.Connected;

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

  protected override createConnection(): signalR.HubConnection
  {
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

  it('joins the group of the live positions with the first subscriber', () =>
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

  it('leaves the group and clears the snapshot when the last subscriber left', () =>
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

  it('joins the group again after a reconnect', () =>
  {
    service.subscribeLivePositions();
    service.connection.reconnect();

    expect(service.connection.invoked).toEqual(['SubscribeLivePositions', 'SubscribeLivePositions']);
  });

  it('joins the group once the connection is established', async () =>
  {
    const lateService = new TestSignalrService(new LoggerService());

    lateService.subscribeLivePositions();
    lateService.startConnection('http://localhost/');

    expect(lateService.connection.invoked).toEqual([]);

    await Promise.resolve();

    expect(lateService.connection.invoked).toEqual(['SubscribeLivePositions']);
  });
});
