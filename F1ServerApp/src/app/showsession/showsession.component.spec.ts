import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MAT_DIALOG_DATA } from '@angular/material/dialog';

import { FinalClassificationViewApiData } from '../data/finalclassificationviewdata_api';
import { SessionViewApiData } from '../data/sessiondata_api';
import { ShowSessionComponent } from './showsession.component';

const baseUrl = 'http://server/';

const practiceColumns = ['position', 'driver', 'team', 'fastestLaptime', 'lapsDriven'];
const raceColumns = ['position', 'driver', 'team', 'gridPosition', 'fastestLaptime', 'pitStops', 'lapsDriven', 'totalRacetime'];
const qualifyingColumns = ['position', 'driver', 'team', 'fastestLaptime'];

// Driver that finished first after starting second, so a position arrow exists
const classification: FinalClassificationViewApiData = {
  dbId: 1,
  participantDbId: 1,
  arrayIndex: 0,
  driverName: 'Driver',
  carNumber: 7,
  teamName: 'Team',
  nationality: '',
  startingPosition: 2,
  finishPosition: 1,
  lapsDriven: 10,
  pitStops: 1,
  fastestLapTime: '01:20.000',
  fastestLapTimeDifference: '',
  isFastestSessionLapTime: false,
  totalRaceTime: '',
  raceTimeDifference: '',
  penaltiesTime: 0,
  numberOfPenalties: 0
};

describe('ShowSessionComponent classification', () =>
{
  let fixture: ComponentFixture<ShowSessionComponent>;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      imports: [ShowSessionComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: 'BASE_URL', useValue: baseUrl },
        { provide: MAT_DIALOG_DATA, useValue: { sessionId: 5 } }
      ]
    });

    fixture = TestBed.createComponent(ShowSessionComponent);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  // Opens the dialog of a session of the given type and answers the session and its classification
  function openSession(sessionType: number): void
  {
    const session: SessionViewApiData =
    {
      sessionDbId: 5,
      gameVersion: 'Game',
      track: 'Monza',
      formulaType: 0,
      sessionType: sessionType,
      cars: 20,
      aiDifficulty: 50,
      weather: 0
    };

    fixture.detectChanges();

    httpTesting.expectOne(baseUrl + 'api/sessions/session/5').flush(session);
    httpTesting.expectOne(baseUrl + 'api/finalclassification/5').flush([classification]);
    fixture.detectChanges();
  }

  // Is the position arrow of the first row hidden?
  function isArrowHidden(): boolean
  {
    const arrow = (fixture.nativeElement as HTMLElement).querySelector('img.img-position') as HTMLImageElement;

    return arrow.hasAttribute('hidden');
  }

  // AC8
  it('AC8: shows practice columns for a time trial', () =>
  {
    openSession(13);

    expect(fixture.componentInstance.displayedColumns, 'columns').toEqual(practiceColumns);
    expect(isArrowHidden(), 'arrow hidden').toBe(true);
  });

  // AC8
  it('AC8: shows qualifying columns for a sprint shootout', () =>
  {
    openSession(14);

    expect(fixture.componentInstance.displayedColumns, 'columns').toEqual(qualifyingColumns);
    expect(isArrowHidden(), 'arrow hidden').toBe(true);
  });

  // AC8
  it('AC8: shows race columns and the arrow for a sprint', () =>
  {
    openSession(100);

    expect(fixture.componentInstance.displayedColumns, 'columns').toEqual(raceColumns);
    expect(isArrowHidden(), 'arrow hidden').toBe(false);
  });
});
