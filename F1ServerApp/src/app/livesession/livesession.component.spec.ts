import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { By } from '@angular/platform-browser';
import { BehaviorSubject } from 'rxjs';

import { SessionViewApiData } from '../data/sessiondata_api';
import { LiveDriverApiData, SessionLiveViewApiData } from '../data/livesessiondata_api';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { SignalrService } from '../services/signalr.service';
import { TrackMapComponent } from '../trackmap/trackmap.component';
import { LiveSessionComponent } from './livesession.component';

// SignalR service without connection, the live session data is answered by the HTTP request of the component
class FakeSignalrService
{
  public readonly livePositions$ = new BehaviorSubject<LivePositionsApiData | null>(null);

  // Starts at 0 like the real service
  public readonly liveSessionId$ = new BehaviorSubject<number>(0);

  // Callback of the component for LiveSessionDataUpdated, null while not registered
  public dataListener: ((data: SessionLiveViewApiData) => void) | null = null;

  public addLiveSessionDataListener(callback: (data: SessionLiveViewApiData) => void): void
  {
    this.dataListener = callback;
  }

  public removeLiveSessionDataListener(): void
  {
    this.dataListener = null;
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

// Live session data of a stored session
function createStoredSession(dbId: number): SessionLiveViewApiData
{
  return { ...liveSessionData, dbId: dbId, weather: 1, fastestLap: 90000 };
}

// Session details as the API answers them
function createSessionDetails(dbId: number, track: string): SessionViewApiData
{
  return { sessionDbId: dbId, gameVersion: 'F1 2025', track: track, formulaType: 0, sessionType: 1, cars: 2, aiDifficulty: 50, weather: 0 };
}

describe('LiveSessionComponent', () =>
{
  let fixture: ComponentFixture<LiveSessionComponent>;
  let signalr: FakeSignalrService;
  let http: HttpTestingController;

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

    signalr = TestBed.inject(SignalrService) as unknown as FakeSignalrService;
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(LiveSessionComponent);
    fixture.detectChanges();

    http.expectOne('http://server/api/livesessiondata/').flush(liveSessionData);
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

  // Shows the stored session 5 with its details answered, returns the component
  function showStoredSession(): LiveSessionComponent
  {
    signalr.dataListener!(createStoredSession(5));
    http.expectOne('http://server/api/sessions/session/5').flush(createSessionDetails(5, 'Monza'));
    http.match(() => true);
    fixture.detectChanges();

    return fixture.componentInstance;
  }

  // The view shows the state of a new LiveSessionViewData
  function expectResetView(component: LiveSessionComponent): void
  {
    expect(component.liveSession.sessionDbId, 'session id').toBe(0);
    expect(component.liveSession.weatherCondition, 'weather').toBe('');
    expect(component.liveSession.fastestLap, 'fastest lap').toBe('');
    expect(component.liveSession.fastestLapDriver, 'fastest lap driver').toBe('');
    expect(component.liveSession.sessionTimeLeft, 'time left').toBe('');
    expect(component.liveSession.gameVersion, 'game version').toBe('');
    expect(component.liveSession.track, 'track').toBe('');
    expect(component.liveSession.formulaType, 'formula').toBe('');
    expect(component.liveSession.sessionType, 'session type').toBe('');
    expect(component.timeTable.length, 'time table').toBe(0);
    expect(component.highlightedCar, 'highlight').toBeNull();
  }

  it('AC1: resets the shown session when the live session id becomes 0', () =>
  {
    const component = showStoredSession();

    expect(component.liveSession.sessionDbId, 'precondition').toBe(5);
    expect(component.timeTable.length, 'precondition rows').toBe(2);
    expect(component.liveSession.track, 'precondition track').toBe('Monza');

    signalr.liveSessionId$.next(0);
    fixture.detectChanges();

    expectResetView(component);
    expect(getRows().length, 'rendered rows').toBe(0);
  });

  it('AC1: ends the highlight of a hovered row when the view resets', () =>
  {
    const component = showStoredSession();
    const trackMap = fixture.debugElement.query(By.directive(TrackMapComponent)).componentInstance as TrackMapComponent;

    getRows()[1].dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();

    expect(component.highlightedCar, 'precondition').toBe(1);

    signalr.liveSessionId$.next(0);
    fixture.detectChanges();

    expect(component.highlightedCar, 'highlight').toBeNull();
    expect(trackMap.highlightedCar(), 'track map highlight').toBeNull();
  });

  it('AC2: ignores session details of the previous session that arrive after the reset', () =>
  {
    signalr.dataListener!(createStoredSession(5));

    const pending = http.expectOne('http://server/api/sessions/session/5');

    signalr.liveSessionId$.next(0);
    pending.flush(createSessionDetails(5, 'Monza'));
    http.match(() => true);
    fixture.detectChanges();

    expectResetView(fixture.componentInstance);
  });

  it('AC2: ignores session details of an earlier session after the data of another session arrived', () =>
  {
    const component = fixture.componentInstance;

    signalr.dataListener!(createStoredSession(5));

    const pendingFirst = http.expectOne('http://server/api/sessions/session/5');

    signalr.dataListener!(createStoredSession(6));

    const pendingSecond = http.expectOne('http://server/api/sessions/session/6');

    pendingFirst.flush(createSessionDetails(5, 'Monza'));
    http.match(() => true);

    expect(component.liveSession.track, 'details of session 5 must not show').toBe('');

    pendingSecond.flush(createSessionDetails(6, 'Spa'));
    http.match(() => true);

    expect(component.liveSession.sessionDbId, 'session id').toBe(6);
    expect(component.liveSession.track, 'details of session 6').toBe('Spa');
  });

  it('AC3: shows the next session after the reset', () =>
  {
    const component = showStoredSession();

    signalr.liveSessionId$.next(0);
    signalr.dataListener!(createStoredSession(6));
    fixture.detectChanges();

    expect(component.liveSession.sessionDbId, 'session id').toBe(6);
    expect(component.timeTable.length, 'time table').toBe(2);
    expect(http.match('http://server/api/sessions/session/6').length, 'details requests').toBe(1);
  });

  it('AC4: keeps the shown session for a non-zero live session id', () =>
  {
    const component = showStoredSession();

    signalr.liveSessionId$.next(5);
    fixture.detectChanges();

    expect(component.liveSession.sessionDbId, 'session id').toBe(5);
    expect(component.liveSession.track, 'track').toBe('Monza');
    expect(component.timeTable.length, 'time table').toBe(2);
  });

  it('AC5: stops listening to the live session id when destroyed', () =>
  {
    const component = showStoredSession();

    expect(signalr.liveSessionId$.observed, 'listening while shown').toBe(true);

    fixture.destroy();

    expect(signalr.liveSessionId$.observed, 'listening after destroy').toBe(false);
    expect(component.liveSession.sessionDbId, 'unchanged').toBe(5);
  });
});
