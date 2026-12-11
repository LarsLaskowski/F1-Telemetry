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
  hasShape: false,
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

  // Creates a championship of the given API data on the test HTTP client
  function createChampionship(data: Partial<ChampionshipViewApiData>): ChampionshipViewData
  {
    const created = new ChampionshipViewData(TestBed.inject(HttpClient), 'http://server/');

    created.setChampionshipData({ championshipId: 1, gameVersionName: 'F1 25', number: 2, ...data } as unknown as ChampionshipViewApiData);

    return created;
  }

  // Resolves with true when the promise settles shortly, with false when it stays pending
  async function settles(promise: Promise<void>): Promise<boolean>
  {
    const pending = new Promise<boolean>(resolve => setTimeout(() => resolve(false), 200));

    return Promise.race([promise.then(() => true), pending]);
  }

  // Acceptance criterion AC3
  it('AC3: keeps the API order when track responses arrive in reverse order', async () =>
  {
    const loading = championship.loadTracks();

    httpTesting.expectOne('http://server/api/tracks/track/2').flush({ ...trackApiData, trackId: 22, trackNumber: 26 });
    httpTesting.expectOne('http://server/api/tracks/track/1').flush({ ...trackApiData, trackId: 11, trackNumber: 31 });

    await loading;

    expect(championship.tracks.map(track => track.trackNumber)).toEqual([31, 26]);
  });

  // Acceptance criterion AC4
  it('AC4: names the championship with its mode', () =>
  {
    const expectedNames = ['F1 25 - Career - Season 2', 'F1 25 - My team - Season 2', 'F1 25 - Solo championship - Season 2'];

    const names = [0, 1, 2].map(mode => createChampionship({ mode: mode, tracks: [] }).championshipName);

    expect(names).toEqual(expectedNames);
  });

  // Acceptance criterion AC7
  it('AC7: finishes loading without tracks', async () =>
  {
    const empty = createChampionship({ tracks: [] });

    expect(await settles(empty.loadTracks())).toBe(true);
    expect(empty.isTracksLoaded).toBe(true);
    expect(empty.tracks).toEqual([]);
  });

  // Acceptance criterion AC7
  it('AC7: finishes loading when tracks are missing', async () =>
  {
    const missing = createChampionship({ tracks: undefined });

    expect(await settles(missing.loadTracks())).toBe(true);
    expect(missing.isTracksLoaded).toBe(true);
    expect(missing.tracks).toEqual([]);
  });

  // Acceptance criterion AC4
  it('AC4: leaves out an unknown mode', () =>
  {
    const names = [3, 99, -1].map(mode => createChampionship({ mode: mode, tracks: [] }).championshipName);

    expect(names).toEqual(['F1 25 - Season 2', 'F1 25 - Season 2', 'F1 25 - Season 2']);
  });
});
