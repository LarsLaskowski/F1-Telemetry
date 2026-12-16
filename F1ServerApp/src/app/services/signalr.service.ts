import { Injectable } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { BehaviorSubject, Observable } from 'rxjs';

import { SessionLiveViewApiData } from '../data/livesessiondata_api';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { LoggerService } from './logger.service';

@Injectable({ providedIn: 'root' })

export class SignalrService
{
  private readonly isLiveSessionSubject: BehaviorSubject<boolean> = new BehaviorSubject<boolean>(false);
  private readonly liveSessionIdSubject: BehaviorSubject<number> = new BehaviorSubject<number>(0);
  private readonly hubConnectedSubject: BehaviorSubject<boolean> = new BehaviorSubject<boolean>(false);
  private readonly livePositionsSubject: BehaviorSubject<LivePositionsApiData | null> = new BehaviorSubject<LivePositionsApiData | null>(null);

  public readonly isLiveSession$: Observable<boolean> = this.isLiveSessionSubject.asObservable();
  public readonly liveSessionId$: Observable<number> = this.liveSessionIdSubject.asObservable();
  public readonly hubConnected$: Observable<boolean> = this.hubConnectedSubject.asObservable();

  // Latest snapshot of the live positions, only received while at least one component subscribed to them
  public readonly livePositions$: Observable<LivePositionsApiData | null> = this.livePositionsSubject.asObservable();

  // Delay before the second start attempt, and before every further one
  public static readonly firstStartRetryDelay = 5000;
  public static readonly startRetryDelay = 15000;

  private hubConnection?: signalR.HubConnection;

  // Pending retry of a failed start, at most one at any time
  private startRetryTimer?: ReturnType<typeof setTimeout>;

  // Set once the connection was stopped; no further start is scheduled
  private isStopped = false;

  // Number of components that subscribed to the live positions
  private livePositionsSubscribers = 0;

  constructor(private readonly logger: LoggerService)
  {
  }

  public get isLiveSession(): boolean
  {
    return this.isLiveSessionSubject.value;
  }

  public get liveSessionId(): number
  {
    return this.liveSessionIdSubject.value;
  }

  public startConnection(baseUrl: string): void
  {
    if (this.hubConnection !== undefined)
    {
      return;
    }

    this.hubConnection = this.createConnection(baseUrl);

    this.hubConnection.on('livepositionsupdated', (livePositions: LivePositionsApiData | null) =>
    {
      if (this.livePositionsSubscribers > 0)
      {
        this.livePositionsSubject.next(livePositions);
      }
    });

    this.hubConnection.onreconnecting(() => this.hubConnectedSubject.next(false));
    this.hubConnection.onreconnected(() =>
    {
      this.hubConnectedSubject.next(true);

      // The server forgets the subscription of a connection when it reconnects
      this.joinLivePositions();
    });
    this.hubConnection.onclose(() => this.hubConnectedSubject.next(false));

    this.startHub(SignalrService.firstStartRetryDelay);
  }

  // Stops the connection and ends the retry of a failed start
  public stopConnection(): Promise<void>
  {
    this.isStopped = true;

    clearTimeout(this.startRetryTimer);
    this.startRetryTimer = undefined;

    return this.hubConnection?.stop() ?? Promise.resolve();
  }

  // Starts receiving the live positions, every call needs a matching call of unsubscribeLivePositions
  public subscribeLivePositions(): void
  {
    this.livePositionsSubscribers++;

    if (this.livePositionsSubscribers === 1)
    {
      this.joinLivePositions();
    }
  }

  // Stops receiving the live positions once the last subscriber left
  public unsubscribeLivePositions(): void
  {
    if (this.livePositionsSubscribers === 0)
    {
      return;
    }

    this.livePositionsSubscribers--;

    if (this.livePositionsSubscribers === 0)
    {
      this.livePositionsSubject.next(null);

      if (this.hubConnection?.state === signalR.HubConnectionState.Connected)
      {
        this.hubConnection.invoke('UnsubscribeLivePositions').catch(err => console.error('Error while unsubscribing the live positions: ' + err));
      }
    }
  }

  public addLiveSessionListener(): void
  {
    this.hubConnection?.on('islivesession', (isLiveSession, liveSessionId) =>
    {
      if (isLiveSession !== this.isLiveSession || liveSessionId !== this.liveSessionId)
      {
        this.logger.log('Live session information: ' + isLiveSession + ' id: ' + liveSessionId);
      }

      this.isLiveSessionSubject.next(isLiveSession);
      this.liveSessionIdSubject.next(liveSessionId);
    })
  }

  public addLiveSessionDataListener(callback: (liveSessionData: SessionLiveViewApiData) => void): void
  {
    this.hubConnection?.on('livesessiondataupdated', callback);
  }

  public removeLiveSessionDataListener(callback: (liveSessionData: SessionLiveViewApiData) => void): void
  {
    this.hubConnection?.off('livesessiondataupdated', callback);
  }

  // Creates the connection to the live hub
  protected createConnection(baseUrl: string): signalR.HubConnection
  {
    return new signalR.HubConnectionBuilder().withUrl(baseUrl + 'live', { withCredentials: false }).withAutomaticReconnect().build();
  }

  // Starts the existing connection; a failed start is repeated after the delay on the same connection, so the registered handlers are kept
  private startHub(retryDelay: number): void
  {
    this.hubConnection?.start().then(() =>
    {
      this.logger.log('Connection started');

      this.hubConnectedSubject.next(true);

      this.joinLivePositions();
    },
    err =>
    {
      console.error('Error while start connection: ' + err);

      if (this.isStopped)
      {
        return;
      }

      this.startRetryTimer = setTimeout(() =>
      {
        this.startRetryTimer = undefined;

        this.startHub(SignalrService.startRetryDelay);
      }, retryDelay);
    });
  }

  // Subscribes the connection to the live positions if a component subscribed and the connection is established
  private joinLivePositions(): void
  {
    if (this.livePositionsSubscribers > 0 && this.hubConnection?.state === signalR.HubConnectionState.Connected)
    {
      this.hubConnection.invoke('SubscribeLivePositions').catch(err => console.error('Error while subscribing the live positions: ' + err));
    }
  }
}
