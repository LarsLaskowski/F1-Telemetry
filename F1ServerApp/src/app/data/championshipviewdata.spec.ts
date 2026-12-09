import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { ChampionshipViewData } from './championshipviewdata';
import { ChampionshipViewApiData } from './championshipdata_api';
import { ChampionshipTrackViewApiData } from './championshiptrackdata_api';
import { TrackViewApiData } from './trackviewdata_api';

// Creates the championship track of the API with the given identifier
function createChampionshipTrack(championshipTrackId: number): ChampionshipTrackViewApiData
{
  return { championshipTrackId: championshipTrackId } as ChampionshipTrackViewApiData;
}

const trackApiData: TrackViewApiData = {
  trackId: 7,
  trackNumber: 7,
  trackName: 'Silverstone',
  hasSession: true,
  sessions: 3,
  referenceLapTime: '01:27.097'
};

describe('ChampionshipViewData', () =>
{
  let httpTesting: HttpTestingController;
  let championship: ChampionshipViewData;

  beforeEach(() =>
  {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });

    httpTesting = TestBed.inject(HttpTestingController);
    championship = new ChampionshipViewData(TestBed.inject(HttpClient), 'http://server/');
    championship.setChampionshipData({
      championshipId: 1,
      gameVersionName: 'F1 25',
      number: 1,
      tracks: [createChampionshipTrack(1), createChampionshipTrack(2)]
    } as unknown as ChampionshipViewApiData);

    vi.spyOn(console, 'info').mockImplementation(() => undefined);
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
  });

  afterEach(() =>
  {
    vi.restoreAllMocks();
    httpTesting.verify();
  });

  // Loads the tracks, answers the first request with the track and the second one with the given status
  async function loadWithSecondTrackStatus(status: number, statusText: string): Promise<void>
  {
    const loading = championship.loadTracks();

    httpTesting.expectOne('http://server/api/tracks/track/1').flush(trackApiData);
    httpTesting.expectOne('http://server/api/tracks/track/2').flush(null, { status: status, statusText: statusText });

    await loading;
  }

  // Acceptance criterion AC10
  it('finishes loading the tracks when a track is not found', async () =>
  {
    await loadWithSecondTrackStatus(404, 'Not Found');

    expect(championship.isTracksLoaded).toBe(true);
    expect(championship.tracks.map(track => track.trackId)).toEqual([7]);
  });

  // Acceptance criterion AC10
  it('finishes loading the tracks when a track request fails', async () =>
  {
    await loadWithSecondTrackStatus(500, 'Server Error');

    expect(championship.isTracksLoaded).toBe(true);
    expect(championship.tracks.map(track => track.trackId)).toEqual([7]);
  });
});
