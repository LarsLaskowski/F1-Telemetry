import { TestBed } from '@angular/core/testing';
import { HTTP_INTERCEPTORS, HttpClient, HttpErrorResponse, HttpResponse, provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';

import { SessionViewApiData } from '../data/sessiondata_api';
import { SessionPageResultApi } from '../data/sessionpageresult_api';
import { DemoApiInterceptor } from './demo-api.interceptor';

function createSession(sessionDbId: number): SessionViewApiData
{
  return { sessionDbId: sessionDbId, gameVersion: 'F1 25', track: 'Monza', formulaType: 0, sessionType: 10, cars: 20, aiDifficulty: 90, weather: 0 };
}

describe('DemoApiInterceptor', () =>
{
  let http: HttpClient;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    TestBed.configureTestingModule(
    {
      providers:
      [
        provideHttpClient(withInterceptorsFromDi()),
        provideHttpClientTesting(),
        { provide: HTTP_INTERCEPTORS, useClass: DemoApiInterceptor, multi: true }
      ]
    });

    http = TestBed.inject(HttpClient);
    httpTesting = TestBed.inject(HttpTestingController);
  });

  afterEach(() =>
  {
    httpTesting.verify();
  });

  it('loads an API response from the lower case demo data file', () =>
  {
    let result: unknown;

    http.get('api/FastestLap/FastestLapDataOfSession/5').subscribe(data => result = data);

    httpTesting.expectOne('demo-data/api/fastestlap/fastestlapdataofsession/5.json').flush({ sessionId: 5 });

    expect(result).toEqual({ sessionId: 5 });
  });

  it('keeps the base URL and drops a trailing slash', () =>
  {
    http.get('https://demo/app/api/livesessiondata/').subscribe();

    const request = httpTesting.expectOne('https://demo/app/demo-data/api/livesessiondata.json');

    expect(request.request.method).toBe('GET');

    request.flush({});
  });

  it('answers the health check without a file', () =>
  {
    let status = 0;

    http.get('api/health', { observe: 'response' }).subscribe(response => status = response.status);

    expect(status).toBe(200);
  });

  it('cuts the requested page out of all sessions', () =>
  {
    let result: SessionPageResultApi<SessionViewApiData> | undefined;
    const sessions = [1, 2, 3, 4, 5].map(createSession);

    http.get<SessionPageResultApi<SessionViewApiData>>('api/sessions', { params: { pageIndex: '1', pageSize: '2' } }).subscribe(data => result = data);

    httpTesting.expectOne('demo-data/api/sessions.json').flush({ items: sessions, totalCount: sessions.length });

    expect(result?.items.map(item => item.sessionDbId)).toEqual([3, 4]);
    expect(result?.totalCount).toBe(5);
  });

  it('rejects changes', () =>
  {
    let error: HttpErrorResponse | undefined;

    http.delete('api/sessions/deletesession/1/1234').subscribe({ error: (err: HttpErrorResponse) => error = err });

    expect(error?.status).toBe(405);
  });

  it('passes requests outside of the API through', () =>
  {
    let result: unknown;

    http.get('demo-data/live/recording.json').subscribe(data => result = data);

    httpTesting.expectOne('demo-data/live/recording.json').flush({ duration: 1 });

    expect(result).toEqual({ duration: 1 });
  });

  it('keeps other events of the sessions request', () =>
  {
    let responses = 0;

    http.get('api/sessions', { observe: 'response' }).subscribe(response => responses += response instanceof HttpResponse ? 1 : 0);

    httpTesting.expectOne('demo-data/api/sessions.json').flush(null);

    expect(responses).toBe(1);
  });
});
