import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';

import { FastestLapSessionViewApiData } from '../data/fastestlapsessionviewdata_api';
import { SessionViewApiData } from '../data/sessiondata_api';
import { SessionsComponent } from './sessions.component';

const baseUrl = 'http://server/';

// Session of the page list
function createSession(sessionDbId: number, track: string): SessionViewApiData
{
  return {
    sessionDbId: sessionDbId,
    gameVersion: 'Game',
    track: track,
    formulaType: 0,
    sessionType: 10,
    cars: 20,
    aiDifficulty: 50,
    weather: 0
  };
}

// Answer of the fastest lap request of a session, only the driver differs
function createFastestLap(sessionId: number, driver: string): FastestLapSessionViewApiData
{
  return {
    sessionId: sessionId,
    fastestSector1: '', fastestSector2: '', fastestSector3: '',
    fastestHumanSector1: '', fastestHumanSector2: '', fastestHumanSector3: '',
    fastestSector1Driver: '', fastestSector1DriverId: 0, isFastestSector1DriverHuman: true,
    fastestSector2Driver: '', fastestSector2DriverId: 0, isFastestSector2DriverHuman: true,
    fastestSector3Driver: '', fastestSector3DriverId: 0, isFastestSector3DriverHuman: true,
    fastestLap: '01:20.000',
    fastestLapDriver: driver,
    fastestLapDriverId: 1,
    fastestLapSector1: '', fastestLapSector2: '', fastestLapSector3: '',
    isFastestLapSector1: false, isFastestLapSector2: false, isFastestLapSector3: false,
    theoreticalFastestLap: '',
    isFastestLapDriverHuman: true,
    humanPlayersFastestLap: '',
    referenceLapTime: '', referenceSector1Time: '', referenceSector2Time: '', referenceSector3Time: '',
    referenceDifferenceHumanLapTime: '', referenceDifferenceHumanSector1Time: '',
    referenceDifferenceHumanSector2Time: '', referenceDifferenceHumanSector3Time: ''
  };
}

describe('SessionsComponent filter', () =>
{
  let fixture: ComponentFixture<SessionsComponent>;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      imports: [SessionsComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: 'BASE_URL', useValue: baseUrl }
      ]
    });

    fixture = TestBed.createComponent(SessionsComponent);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  // Answers the pending request of a page
  function answerPage(pageIndex: number, sessions: SessionViewApiData[]): void
  {
    const request = httpTesting.expectOne(req => req.url === baseUrl + 'api/sessions' && req.params.get('pageIndex') === pageIndex.toString());

    request.flush({ items: sessions, totalCount: 100 });
    fixture.detectChanges();
  }

  // Answers the pending fastest lap request of a session
  function answerFastestLap(sessionId: number, driver: string): void
  {
    httpTesting.expectOne(baseUrl + 'api/FastestLap/FastestLapDataOfSession/' + sessionId).flush(createFastestLap(sessionId, driver));
    fixture.detectChanges();
  }

  // Loads the first page and answers the fastest lap of each session with the driver 'Driver <id>'
  function loadFirstPage(sessions: SessionViewApiData[]): void
  {
    fixture.detectChanges();

    answerPage(0, sessions);

    sessions.forEach(session => answerFastestLap(session.sessionDbId, 'Driver ' + session.sessionDbId));
  }

  // Types a filter text into the filter field the way a user does
  function typeFilter(text: string): void
  {
    const input = (fixture.nativeElement as HTMLElement).querySelector('input') as HTMLInputElement;

    input.value = text;
    input.dispatchEvent(new Event('keyup'));
    fixture.detectChanges();
  }

  // Tracks of the rows the table shows
  function shownTracks(): string[]
  {
    const rows = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('tr.session-row'));

    return rows.map(row => row.querySelector('td:nth-child(2)')?.textContent?.trim() ?? '');
  }

  const firstPage = [createSession(1, 'Monza'), createSession(2, 'Spa'), createSession(3, 'Suzuka')];

  // AC3
  it('AC3: shows only the matching rows of the page', () =>
  {
    loadFirstPage(firstPage);

    expect(shownTracks(), 'without a filter').toEqual(['Monza', 'Spa', 'Suzuka']);

    typeFilter('  SUZ ');

    expect(shownTracks(), 'track filter').toEqual(['Suzuka']);

    typeFilter('driver 2');

    expect(shownTracks(), 'driver filter').toEqual(['Spa']);

    typeFilter('server');

    expect(shownTracks(), 'the base URL matches no row').toEqual([]);
  });

  // AC3
  it('AC3: keeps the filter on the next page', () =>
  {
    loadFirstPage(firstPage);
    typeFilter('monza');

    fixture.componentInstance.loadSessions(1, 15);
    answerPage(1, [createSession(4, 'Monza'), createSession(5, 'Imola')]);
    answerFastestLap(4, 'Driver 4');
    answerFastestLap(5, 'Driver 5');

    expect(shownTracks()).toEqual(['Monza']);
  });

  // AC3
  it('AC3: shows every row once the filter is emptied', () =>
  {
    loadFirstPage(firstPage);
    typeFilter('spa');

    expect(shownTracks(), 'filtered').toEqual(['Spa']);

    typeFilter('');

    expect(shownTracks(), 'emptied').toEqual(['Monza', 'Spa', 'Suzuka']);
  });

  // AC3 (challenge note: the driver arrives after the page)
  it('AC3: shows a row that matches only the fastest lap driver once the driver is known', () =>
  {
    loadFirstPage(firstPage);
    typeFilter('verstappen');

    fixture.componentInstance.loadSessions(1, 15);
    answerPage(1, [createSession(4, 'Monza'), createSession(5, 'Imola')]);

    expect(shownTracks(), 'the driver is not known yet').toEqual([]);

    answerFastestLap(4, 'Max Verstappen');
    answerFastestLap(5, 'Driver 5');

    expect(shownTracks(), 'the driver is known').toEqual(['Monza']);
  });

  // AC3
  it('AC3: keeps every row when a driver becomes known with an empty filter', () =>
  {
    fixture.detectChanges();
    answerPage(0, firstPage);
    answerFastestLap(1, 'Driver 1');

    expect(shownTracks(), 'one driver known').toEqual(['Monza', 'Spa', 'Suzuka']);

    answerFastestLap(2, 'Driver 2');
    answerFastestLap(3, 'Driver 3');

    expect(shownTracks(), 'all drivers known').toEqual(['Monza', 'Spa', 'Suzuka']);
  });
});
