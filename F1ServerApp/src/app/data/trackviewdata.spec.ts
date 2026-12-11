import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { TrackShapePointApiData } from './trackshapepointdata_api';
import { TrackViewApiData } from './trackviewdata_api';
import { TrackViewData } from './trackviewdata';

const trackApiData: TrackViewApiData = {
  trackId: 7,
  trackNumber: 7,
  trackName: 'Silverstone',
  hasSession: true,
  hasShape: true,
  sessions: 3,
  referenceLapTime: '01:27.097'
};

const points: TrackShapePointApiData[] = [
  { pointIndex: 0, lapDistance: 0, positionX: 0, positionY: 0, positionZ: 0 },
  { pointIndex: 1, lapDistance: 5, positionX: 100, positionY: 0, positionZ: 0 },
  { pointIndex: 2, lapDistance: 10, positionX: 100, positionY: 0, positionZ: 100 }
];

describe('TrackViewData', () =>
{
  let httpTesting: HttpTestingController;
  let track: TrackViewData;
  let updates: number;

  beforeEach(() =>
  {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });

    httpTesting = TestBed.inject(HttpTestingController);
    track = new TrackViewData(TestBed.inject(HttpClient), 'http://server/');
    updates = 0;

    track.setTrackApiData(trackApiData, () => updates++);

    httpTesting.expectOne('http://server/api/fastestlap/fastestlap/7').flush([]);
  });

  afterEach(() =>
  {
    vi.restoreAllMocks();
    httpTesting.verify();
  });

  it('shows the learned outline of the most recent game version', () =>
  {
    httpTesting.expectOne('http://server/api/tracks/track/7/shape').flush(points);

    expect(track.shape?.path).toBe('M0 0 L100 0 L100 100 Z');
    expect(updates).toBeGreaterThan(0);
  });

  it('keeps the stored image while the track was not learned', () =>
  {
    const log = vi.spyOn(console, 'log').mockImplementation(() => undefined);

    httpTesting.expectOne('http://server/api/tracks/track/7/shape').flush(null, { status: 404, statusText: 'Not Found' });

    expect(track.shape).toBeNull();
    expect(track.imagePath).toBe('assets/tracks/track-7.png');
    expect(log).not.toHaveBeenCalled();
  });

  it('AC4: requests no outline for a track without a learned outline', () =>
  {
    // The track of the setup asks for its outline, answered here so only the new track is checked
    httpTesting.expectOne('http://server/api/tracks/track/7/shape').flush(points);

    const unlearned = new TrackViewData(TestBed.inject(HttpClient), 'http://server/');

    unlearned.setTrackApiData({ ...trackApiData, trackId: 8, trackNumber: 8, hasShape: false }, () => undefined);

    httpTesting.expectOne('http://server/api/fastestlap/fastestlap/8').flush([]);
    httpTesting.expectNone('http://server/api/tracks/track/8/shape');

    expect(unlearned.shape, 'no outline').toBeNull();
    expect(unlearned.imagePath, 'stored image kept').toBe('assets/tracks/track-8.png');
  });

  it('keeps the stored image and logs a failed request', () =>
  {
    const log = vi.spyOn(console, 'log').mockImplementation(() => undefined);

    httpTesting.expectOne('http://server/api/tracks/track/7/shape').flush(null, { status: 500, statusText: 'Server Error' });

    expect(track.shape).toBeNull();
    expect(log).toHaveBeenCalled();
  });
});
