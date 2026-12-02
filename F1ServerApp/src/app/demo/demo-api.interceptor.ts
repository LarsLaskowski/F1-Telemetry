import { HttpErrorResponse, HttpEvent, HttpHandler, HttpInterceptor, HttpParams, HttpRequest, HttpResponse } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, map, of, throwError } from 'rxjs';

import { SessionViewApiData } from '../data/sessiondata_api';
import { SessionPageResultApi } from '../data/sessionpageresult_api';

// Folder of the API responses written by the demo exporter, relative to the base URL
export const DemoApiDataPath = 'demo-data/api/';

// Page size of the sessions endpoint if the request does not contain one, same default as the server
const DefaultSessionsPageSize = 15;

// Finds the API path of a request URL, e.g. "sessions/session/5" in "https://server/api/sessions/session/5"
const ApiPathPattern = /(^|\/)api\/([^?#]*)/i;

// Serves the API requests of the demo from the static JSON files written by the demo exporter,
// a request for api/a/b/c is answered with demo-data/api/a/b/c.json (lower case, the server routes are case-insensitive)
@Injectable()
export class DemoApiInterceptor implements HttpInterceptor
{
  public intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>>
  {
    const match = ApiPathPattern.exec(request.url);

    if (match === null)
    {
      return next.handle(request);
    }

    // The demo has no server, so nothing can be changed
    if (request.method !== 'GET')
    {
      return throwError(() => new HttpErrorResponse({ status: 405, statusText: 'Not available in the demo', url: request.url }));
    }

    const baseUrl = request.url.substring(0, match.index + match[1].length);
    const apiPath = match[2].replace(/\/+$/, '').toLowerCase();

    switch (apiPath)
    {
      case 'health':
      {
        return of(new HttpResponse({ status: 200, body: 'Healthy', url: request.url }));
      }

      // Starts the live session broadcast on the server, the demo replays the recording anyway
      case 'livesession':
      {
        return of(new HttpResponse({ status: 200, body: null, url: request.url }));
      }

      case 'sessions':
      {
        return this.loadSessionsPage(request, next, baseUrl);
      }

      default:
      {
        return next.handle(request.clone({ url: baseUrl + DemoApiDataPath + apiPath + '.json' }));
      }
    }
  }

  // The exporter writes all sessions into one file, the requested page is cut out of it
  private loadSessionsPage(request: HttpRequest<unknown>, next: HttpHandler, baseUrl: string): Observable<HttpEvent<unknown>>
  {
    const pageIndex = Number(request.params.get('pageIndex') ?? 0);
    const pageSize = Number(request.params.get('pageSize') ?? DefaultSessionsPageSize);

    return next.handle(request.clone({ url: baseUrl + DemoApiDataPath + 'sessions.json', params: new HttpParams() })).pipe(map(event =>
    {
      if (event instanceof HttpResponse)
      {
        const items = (event.body as SessionPageResultApi<SessionViewApiData> | null)?.items ?? [];

        return event.clone({ body: { items: items.slice(pageIndex * pageSize, (pageIndex + 1) * pageSize), totalCount: items.length } });
      }

      return event;
    }));
  }
}
