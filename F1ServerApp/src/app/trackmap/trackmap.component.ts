import { ChangeDetectionStrategy, Component, Inject, OnDestroy, OnInit, computed, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';

import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { TrackShapePointApiData } from '../data/trackshapepointdata_api';
import { SignalrService } from '../services/signalr.service';
import { TrackMap, TrackMapGeometry } from '../utils/trackmap';

// State of the track outline shown by the map
export type TrackMapState = 'waiting' | 'loading' | 'notLearned' | 'ready' | 'failed';

@Component(
{
  selector: 'app-track-map',
  templateUrl: './trackmap.component.html',
  styleUrls: ['./trackmap.component.css'],
  changeDetection: ChangeDetectionStrategy.OnPush
})

// Live map of the learned track outline with a dot per car, the positions arrive about 10 times per second
export class TrackMapComponent implements OnInit, OnDestroy
{
  // Delay in milliseconds before a track outline that is not learned yet is requested again
  public static readonly retryDelay = 30000;

  public readonly state = signal<TrackMapState>('waiting');
  public readonly geometry = signal<TrackMapGeometry | null>(null);
  public readonly cars = computed(() => TrackMap.createCars(this.livePositions()?.cars ?? []));

  private readonly livePositions = signal<LivePositionsApiData | null>(null);
  private readonly serviceUrl: string;
  private positionsSubscription?: Subscription;
  private shapeSubscription?: Subscription;
  private shapeKey = '';
  private lastShapeRequest = 0;

  constructor(private readonly http: HttpClient, private readonly signalrService: SignalrService, @Inject('BASE_URL') baseUrl: string)
  {
    this.serviceUrl = baseUrl;
  }

  ngOnInit()
  {
    this.signalrService.subscribeLivePositions();

    this.positionsSubscription = this.signalrService.livePositions$.subscribe(livePositions => this.handleLivePositions(livePositions));
  }

  ngOnDestroy()
  {
    this.positionsSubscription?.unsubscribe();
    this.shapeSubscription?.unsubscribe();

    this.signalrService.unsubscribeLivePositions();
  }

  // Takes over a snapshot and loads the outline when the track changed or when an outline that was not learned
  // yet may be available now, the server learns it during the first laps of a session
  private handleLivePositions(livePositions: LivePositionsApiData | null): void
  {
    this.livePositions.set(livePositions);

    if (livePositions === null || livePositions.trackDbId <= 0)
    {
      return;
    }

    const shapeKey = livePositions.trackDbId + '/' + livePositions.gameVersionDbId;
    const isRetryDue = (this.state() === 'notLearned' || this.state() === 'failed')
                       && Date.now() - this.lastShapeRequest >= TrackMapComponent.retryDelay;

    if (shapeKey !== this.shapeKey || isRetryDue)
    {
      this.loadShape(shapeKey, livePositions.trackDbId, livePositions.gameVersionDbId);
    }
  }

  // Loads the learned outline of the track for the game version
  private loadShape(shapeKey: string, trackDbId: number, gameVersionDbId: number): void
  {
    if (shapeKey !== this.shapeKey)
    {
      this.geometry.set(null);
    }

    this.shapeKey = shapeKey;
    this.lastShapeRequest = Date.now();
    this.state.set('loading');

    this.shapeSubscription?.unsubscribe();
    this.shapeSubscription = this.http.get<TrackShapePointApiData[]>(this.serviceUrl + 'api/tracks/track/' + trackDbId + '/shape/' + gameVersionDbId).subscribe(
    {
      next: (points) =>
      {
        const geometry = TrackMap.createGeometry(points ?? []);

        this.geometry.set(geometry);
        this.state.set(geometry ? 'ready' : 'notLearned');
      },
      error: (err: HttpErrorResponse) =>
      {
        if (err.status === 404)
        {
          this.state.set('notLearned');
        }
        else
        {
          console.error(err);

          this.state.set('failed');
        }
      }
    });
  }
}
