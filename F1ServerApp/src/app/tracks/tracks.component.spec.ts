import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting, TestRequest } from '@angular/common/http/testing';
import { MatSlideToggleChange } from '@angular/material/slide-toggle';
import { provideRouter } from '@angular/router';

import { TrackViewApiData } from '../data/trackviewdata_api';
import { TracksComponent } from './tracks.component';

const baseUrl = 'http://server/';
const tracksUrl = baseUrl + 'api/tracks';

// Track of the track list, the database id (trackId) differs from the track number
function createTrack(trackId: number, trackName: string, hasSession: boolean, hasShape: boolean, sessions: number): TrackViewApiData
{
  return {
    trackId: trackId,
    trackNumber: trackId + 100,
    trackName: trackName,
    hasSession: hasSession,
    hasShape: hasShape,
    sessions: sessions,
    referenceLapTime: '01:30.000'
  };
}

// Track with sessions (id 11) and track without sessions (id 22)
const withSessions = createTrack(11, 'Abu Dhabi', true, true, 3);
const withoutSessions = createTrack(22, 'Baku', false, true, 0);
const allTracks = [withSessions, withoutSessions];

describe('TracksComponent', () =>
{
  let fixture: ComponentFixture<TracksComponent>;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      imports: [TracksComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: 'BASE_URL', useValue: baseUrl }
      ]
    });

    fixture = TestBed.createComponent(TracksComponent);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  // Requests of the track list that were not answered yet
  function pendingLists(): TestRequest[]
  {
    return httpTesting.match(tracksUrl);
  }

  // Answers the one pending request of the track list and renders the cards
  function answerList(tracks: TrackViewApiData[]): void
  {
    const requests = pendingLists();

    expect(requests.length, 'one pending request of the track list').toBe(1);

    requests[0].flush(tracks);
    fixture.detectChanges();
  }

  // Answers the requests of fastest laps and shapes of the tracks that are still open
  function answerDetails(): void
  {
    const details = httpTesting.match(request => request.url.includes('/api/fastestlap/fastestlap/') || request.url.endsWith('/shape'));

    details.filter(request => request.cancelled === false).forEach(request => request.flush([]));
    fixture.detectChanges();
  }

  // Toggles the switch "Tracks with sessions"
  function toggleSessions(checked: boolean): void
  {
    fixture.componentInstance.trackSessionToggled({ checked: checked } as MatSlideToggleChange);
  }

  // Toggles the switch "With reference time"
  function toggleReferenceTime(checked: boolean): void
  {
    fixture.componentInstance.trackReferenceTimeToggled({ checked: checked } as MatSlideToggleChange);
  }

  // Cards of the tracks that are shown
  function cards(): HTMLElement[]
  {
    return Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('mat-card'));
  }

  // Names of the tracks that are shown
  function shownNames(): string[]
  {
    return cards().map(card => card.querySelector('mat-card-title')?.textContent?.trim() ?? '');
  }

  // Loads the list with every track of the test and switches the switch off or keeps it on
  function loadAllTracks(sessionsOnly: boolean): void
  {
    fixture.detectChanges();
    answerList(allTracks);
    answerDetails();

    if (sessionsOnly === false)
    {
      toggleSessions(false);
      answerList(allTracks);
      answerDetails();
    }
  }

  // AC4
  it('AC4: shows every track with the switch off', () =>
  {
    loadAllTracks(false);

    expect(shownNames()).toEqual(['Abu Dhabi', 'Baku']);
  });

  // AC4
  it('AC4: shows only tracks with sessions with the switch on', () =>
  {
    loadAllTracks(false);

    toggleSessions(true);
    answerList(allTracks);
    answerDetails();

    expect(shownNames()).toEqual(['Abu Dhabi']);
  });

  // AC4
  it('AC4: keeps the selection when reference time is switched', () =>
  {
    loadAllTracks(true);

    toggleReferenceTime(true);
    answerList(allTracks);
    answerDetails();

    expect(shownNames(), 'switch on').toEqual(['Abu Dhabi']);

    toggleSessions(false);
    answerList(allTracks);
    answerDetails();
    toggleReferenceTime(true);
    answerList(allTracks);
    answerDetails();

    expect(shownNames(), 'switch off').toEqual(['Abu Dhabi', 'Baku']);
  });

  // AC5
  it('AC5: cancels the pending load and shows each track once', () =>
  {
    fixture.detectChanges();

    toggleReferenceTime(true);

    const requests = pendingLists();

    expect(requests.length, 'both loads asked').toBe(2);
    expect(requests[0].cancelled, 'the first load is cancelled').toBe(true);

    requests[1].flush(allTracks);
    fixture.detectChanges();

    expect(shownNames()).toEqual(['Abu Dhabi']);
  });

  // AC5
  it('AC5: loads laps and shapes only for shown tracks', () =>
  {
    fixture.detectChanges();
    answerList(allTracks);

    expect(httpTesting.match(baseUrl + 'api/fastestlap/fastestlap/11').length, 'laps of the shown track').toBe(1);
    expect(httpTesting.match(baseUrl + 'api/tracks/track/11/shape').length, 'shape of the shown track').toBe(1);
    expect(httpTesting.match(baseUrl + 'api/fastestlap/fastestlap/22').length, 'laps of the hidden track').toBe(0);
    expect(httpTesting.match(baseUrl + 'api/tracks/track/22/shape').length, 'shape of the hidden track').toBe(0);
  });

  // AC3
  it('AC3: requests outlines only for shown tracks with a learned outline', () =>
  {
    const unlearned = createTrack(33, 'Cairo', true, false, 2);

    fixture.detectChanges();
    answerList([withSessions, unlearned, withoutSessions]);

    expect(httpTesting.match(baseUrl + 'api/tracks/track/11/shape').length, 'shape of the learned track').toBe(1);
    expect(httpTesting.match(baseUrl + 'api/fastestlap/fastestlap/33').length, 'laps of the unlearned track').toBe(1);
    expect(httpTesting.match(baseUrl + 'api/tracks/track/33/shape').length, 'shape of the unlearned track').toBe(0);
    expect(httpTesting.match(baseUrl + 'api/tracks/track/22/shape').length, 'shape of the hidden track').toBe(0);
  });

  // AC6
  it('AC6: links a track with sessions to its sessions page', () =>
  {
    loadAllTracks(true);

    const link = cards()[0].querySelector('mat-card-subtitle a') as HTMLAnchorElement;
    const target = new URL(link.getAttribute('href')?.replace(/^#/, '') ?? '', 'http://host');

    expect(link.textContent?.trim(), 'text of the link').toBe('3 Sessions');
    expect(target.pathname, 'page').toBe('/tracksessionsview');
    expect(target.searchParams.get('trackId'), 'database id, not the track number').toBe('11');
    expect(target.searchParams.get('trackName'), 'track name').toBe('Abu Dhabi');
  });

  // AC6
  it('AC6: does not link a track without sessions', () =>
  {
    loadAllTracks(false);

    const card = cards()[1];

    expect(card.querySelectorAll('mat-card-subtitle a').length, 'no link').toBe(0);
    expect(card.querySelector('mat-card-subtitle')?.textContent, 'the line stays as text').toContain('0 Sessions');
  });

  // AC5
  it('AC5: cancels the pending load when the component is destroyed', () =>
  {
    fixture.detectChanges();

    const requests = pendingLists();

    fixture.destroy();

    expect(requests.length, 'one load asked').toBe(1);
    expect(requests[0].cancelled, 'the load is cancelled').toBe(true);
  });
});
