import { ChangeDetectorRef, Component, Inject, OnDestroy, OnInit } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { SignalrService } from '../services/signalr.service';
import { SessionViewApiData } from '../data/sessiondata_api';
import { SessionLiveViewApiData } from '../data/livesessiondata_api';
import { LiveSessionViewData } from '../data/livesessionviewdata';
import { DriverViewData } from '../data/driverviewdata';
import { LoggerService } from '../services/logger.service';
import { NotificationService } from '../services/notification.service';
import { TrackMapComponent } from '../trackmap/trackmap.component';

@Component(
{
  imports: [CommonModule, TrackMapComponent],
  selector: 'app-livesession',
  templateUrl: './livesession.component.html',
  styleUrls: ['./livesession.component.css']
})

export class LiveSessionComponent implements OnInit, OnDestroy
{
  public liveSession!: LiveSessionViewData;
  public timeTable: DriverViewData[] = [];

  // Car index of the driver whose row of the time table is hovered, the track map highlights this driver
  public highlightedCar: number | null = null;
  private readonly http!: HttpClient;
  private readonly serviceUrl!: string;
  private liveSessionIdSubscription: Subscription | null = null;
  private readonly onLiveSessionDataUpdated = (liveSessionApiData: SessionLiveViewApiData) => { this.handleLiveSessionDataUpdated(liveSessionApiData); };

  // Constructor
  constructor(http: HttpClient, public liveSessionService: SignalrService , @Inject('BASE_URL') baseUrl: string, private readonly changeDetector: ChangeDetectorRef, private readonly logger: LoggerService, private readonly notificationService: NotificationService)
  {
    this.http = http;
    this.serviceUrl = baseUrl;
    this.liveSession = new LiveSessionViewData(http, baseUrl);
  }

  // Initialization
  ngOnInit()
  {
    this.liveSessionService.addLiveSessionDataListener(this.onLiveSessionDataUpdated);
    this.liveSessionIdSubscription = this.liveSessionService.liveSessionId$.subscribe((liveSessionId) => { this.handleLiveSessionIdChanged(liveSessionId); });

    this.http.get<SessionLiveViewApiData>(this.serviceUrl + 'api/livesessiondata/').subscribe(
    {
      next: (liveSessionApiData) => { this.handleLiveSessionDataUpdated(liveSessionApiData); },
      error: (err) =>
      {
        console.error(err);
        this.notificationService.showError('Failed to load live session data.');
      }
    });
  }

  // Deinitialization
  ngOnDestroy()
  {
    this.liveSessionService.removeLiveSessionDataListener(this.onLiveSessionDataUpdated);
    this.liveSessionIdSubscription?.unsubscribe();
    this.liveSessionIdSubscription = null;
  }

  // Highlight a driver on the track map, null ends the highlight
  public highlightDriver(arrayIndex: number | null): void
  {
    this.highlightedCar = arrayIndex;
  }

  // Recompute the time table and the fastest-time highlight classes from the current live session state
  private refreshTimeTable(): void
  {
    let timeTable: DriverViewData[] = [];
    let position = 1;

    if (this.liveSession.timeTable && this.liveSession.timeTable.size > 0)
    {
      this.liveSession.timeTable.forEach((driverNum) =>
      {
        if (this.liveSession.drivers.has(driverNum))
        {
          let driverData = this.liveSession.drivers.get(driverNum);

          if (driverData)
          {
            driverData.setPosition(position);
            driverData.setTimeClasses(this.liveSession.fastestSector1DriverId,
                                       this.liveSession.fastestSector2DriverId,
                                       this.liveSession.fastestSector3DriverId,
                                       this.liveSession.fastestLapDriverId);

            timeTable.push(driverData);

            position += 1;
          }
        }
      });
    }
    else
    {
      this.logger.log("No timetable data available!");
    }

    this.timeTable = timeTable;
  }

  // The server reports live session id 0 once it cleared the live session data, so a view that shows a stored session resets
  private handleLiveSessionIdChanged(liveSessionId: number): void
  {
    if (liveSessionId === 0 && this.liveSession.sessionDbId > 0)
    {
      this.resetView();
    }
  }

  // Show the view as it is before the first live session data arrives
  private resetView(): void
  {
    this.liveSession = new LiveSessionViewData(this.http, this.serviceUrl);
    this.timeTable = [];
    this.highlightedCar = null;
    this.changeDetector.markForCheck();
  }

  // Handle a live session data update pushed by the SignalR hub
  private handleLiveSessionDataUpdated(liveSessionApiData: SessionLiveViewApiData)
  {
    if (liveSessionApiData)
    {
      const previousSessionDbId = this.liveSession.sessionDbId;
      const previousIsFinished = this.liveSession.isFinished;

      this.liveSession.setLiveSessionApiData(liveSessionApiData);
      this.refreshTimeTable();
      this.changeDetector.markForCheck();

      const sessionChanged = this.liveSession.sessionDbId > 0 && this.liveSession.sessionDbId != previousSessionDbId;
      const sessionJustFinished = this.liveSession.isFinished && this.liveSession.isFinished != previousIsFinished;

      if (this.liveSession.sessionDbId > 0 && (sessionChanged || sessionJustFinished))
      {
        this.logger.log("Live session db id " + this.liveSession.sessionDbId);

        this.loadSessionDetails(this.liveSession.sessionDbId);
      }
    }
  }

  // Load session details for the given session once, e.g. when the live session id changes
  private loadSessionDetails(sessionDbId: number)
  {
    this.http.get<SessionViewApiData>(this.serviceUrl + 'api/sessions/session/' + sessionDbId).subscribe(
    {
      next: (sessionApiData) =>
      {
        if (sessionApiData && this.liveSession.sessionDbId === sessionDbId)
        {
          this.liveSession.setSessionApiData(sessionApiData, () => this.changeDetector.markForCheck());
          this.changeDetector.markForCheck();
        }
      },
      error: (err) =>
      {
        console.error(err);
        this.notificationService.showError('Failed to load session details.');
      }
    });
  }
}
