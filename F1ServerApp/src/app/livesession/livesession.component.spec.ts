import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { By } from '@angular/platform-browser';
import { BehaviorSubject } from 'rxjs';

import { LiveDriverApiData, SessionLiveViewApiData } from '../data/livesessiondata_api';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { SignalrService } from '../services/signalr.service';
import { TrackMapComponent } from '../trackmap/trackmap.component';
import { LiveSessionComponent } from './livesession.component';

// SignalR service without connection, the live session data is answered by the HTTP request of the component
class FakeSignalrService
{
  public readonly livePositions$ = new BehaviorSubject<LivePositionsApiData | null>(null);

  public addLiveSessionDataListener(): void
  {
    // The tests load the live session data by HTTP
  }

  public removeLiveSessionDataListener(): void
  {
    // The tests load the live session data by HTTP
  }

  public subscribeLivePositions(): void
  {
    // The track map is not under test
  }

  public unsubscribeLivePositions(): void
  {
    // The track map is not under test
  }
}

// Creates a driver of the live session data
function createDriver(arrayIndex: number): LiveDriverApiData
{
  return {
    arrayIndex: arrayIndex,
    driverName: 'Driver ' + arrayIndex,
    carNumber: arrayIndex + 1,
    gridPosition: arrayIndex + 1,
    carPosition: arrayIndex + 1,
    nationality: '',
    teamName: 'Team',
    currentDriverStatus: 2,
    currentLapTime: 0,
    fastestSector1: 0,
    fastestSector2: 0,
    fastestSector3: 0,
    fastestLapTime: 0,
    lapsDriven: 0,
    currentUsedTyre: 0
  };
}

const liveSessionData: SessionLiveViewApiData = {
  dbId: 0,
  sessionGameId: 0,
  isFinished: false,
  currentCarsOnTrack: 2,
  sessionType: 0,
  sessionDuration: 0,
  sessionTimeLeft: 0,
  airTemperature: 0,
  trackTemperature: 0,
  isSafetyCar: false,
  weather: 0,
  fastestSector1: 0,
  fastestSector1Driver: -1,
  fastestSector2: 0,
  fastestSector2Driver: -1,
  fastestSector3: 0,
  fastestSector3Driver: -1,
  fastestLap: 0,
  fastestLapDriver: -1,
  drivers: [createDriver(0), createDriver(1)],
  timeTable: [0, 1]
};

describe('LiveSessionComponent', () =>
{
  let fixture: ComponentFixture<LiveSessionComponent>;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      imports: [LiveSessionComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: SignalrService, useClass: FakeSignalrService },
        { provide: 'BASE_URL', useValue: 'http://server/' }
      ]
    });

    fixture = TestBed.createComponent(LiveSessionComponent);
    fixture.detectChanges();

    TestBed.inject(HttpTestingController).expectOne('http://server/api/livesessiondata/').flush(liveSessionData);
    fixture.detectChanges();
  });

  // Rows of the time table
  function getRows(): HTMLTableRowElement[]
  {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLTableRowElement>('tr.td-row, tbody > tr')).filter(row => row.querySelector('.td-position'));
  }

  it('highlights the driver of a hovered row on the track map', () =>
  {
    const trackMap = fixture.debugElement.query(By.directive(TrackMapComponent)).componentInstance as TrackMapComponent;
    const rows = getRows();

    expect(rows.length).toBe(2);

    rows[1].dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();

    expect(trackMap.highlightedCar()).toBe(1);
    expect(rows[1].classList).toContain('highlighted-row');

    rows[1].dispatchEvent(new MouseEvent('mouseleave'));
    fixture.detectChanges();

    expect(trackMap.highlightedCar()).toBeNull();
    expect(rows[1].classList).not.toContain('highlighted-row');
  });
});
