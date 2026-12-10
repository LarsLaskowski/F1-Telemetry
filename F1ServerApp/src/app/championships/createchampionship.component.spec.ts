import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';

import { GameViewApiData } from '../data/gameviewdata_api';
import { TrackData } from '../data/trackdata';
import { NotificationService } from '../services/notification.service';
import { CreateChampionshipComponent } from './createchampionship.component';

const createUrl = 'http://server/api/championship/createchampionship';

// Dialog reference that ignores the result the dialog is closed with
class FakeDialogRef
{
  public close(): void
  {
    // nothing to close in a test
  }
}

// Notification service that does not open a snack bar
class FakeNotificationService
{
  public showError(): void
  {
    // nothing to show in a test
  }
}

describe('CreateChampionshipComponent', () =>
{
  let fixture: ComponentFixture<CreateChampionshipComponent>;
  let component: CreateChampionshipComponent;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      imports: [CreateChampionshipComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: 'BASE_URL', useValue: 'http://server/' },
        { provide: MAT_DIALOG_DATA, useValue: {} },
        { provide: MatDialogRef, useClass: FakeDialogRef },
        { provide: NotificationService, useClass: FakeNotificationService }
      ]
    });

    fixture = TestBed.createComponent(CreateChampionshipComponent);
    component = fixture.componentInstance;
    httpTesting = TestBed.inject(HttpTestingController);

    httpTesting.expectOne('http://server/api/games').flush([]);
  });

  afterEach(() =>
  {
    httpTesting.verify();
  });

  // Chooses the game version of the given year in the dialog
  function selectGame(year: number): void
  {
    const game: GameViewApiData = { id: year, gameVersion: 'F1 ' + year, gameVersionCode: '', lastUsed: '', sessions: 0 };

    component.selectedGame = game;
    component.careerMode = 0;
    component.onGameChanged(undefined as never);
  }

  // Returns the tracks the dialog offers for the chosen game version
  function offeredTracks(): TrackData[]
  {
    return Array.from(component.gameTracks);
  }

  // Ticks the offered track of the given name the way the checkbox of the dialog does
  function tick(trackName: string): void
  {
    const track = offeredTracks().find(offered => offered.name == trackName);

    expect(track, `${trackName} should be offered`).toBeDefined();

    component.onTrackSelected(true, track?.index);
  }

  // Creates the championship and returns the track numbers of the request
  function createdTracks(): number[]
  {
    component.createChampionship();

    const request = httpTesting.expectOne(createUrl);
    const body = JSON.parse(request.request.body as string) as { tracks: number[] };

    request.flush(true);

    return body.tracks;
  }

  // Acceptance criterion AC1
  it('AC1: sends Madrid as track 42', () =>
  {
    selectGame(2026);

    ['Madrid', 'Melbourne', 'Shanghai', 'Suzuka', 'Sakhir (Bahrain)', 'Catalunya'].forEach(tick);

    const tracks = createdTracks();

    expect(tracks).toContain(42);
    expect(tracks).not.toContain(37);
  });

  // Acceptance criterion AC1
  it('AC1: offers Austria once in the 2021 calendar', () =>
  {
    selectGame(2021);

    const austria = offeredTracks().filter(track => track.name?.startsWith('Austria'));

    expect(austria.map(track => track.index)).toEqual([17]);
    expect(offeredTracks().some(track => track.name?.includes('Steyr'))).toBe(false);
  });

  // Acceptance criterion AC2
  it('AC2: sends only the ticked tracks of the chosen game version in calendar order', () =>
  {
    // Miami is only in the 2026 calendar: ticked there, it must not be sent for 2020
    selectGame(2026);
    tick('Miami');

    selectGame(2020);
    ['Monaco', 'Melbourne', 'Catalunya', 'Paul Ricard', 'Shanghai', 'Sakhir (Bahrain)'].forEach(tick);

    // 2020 calendar order of the ticked tracks: Melbourne 0, Sakhir 3, Shanghai 2, Catalunya 4, Monaco 5, Paul Ricard 1
    expect(createdTracks()).toEqual([0, 3, 2, 4, 5, 1]);
  });
});
