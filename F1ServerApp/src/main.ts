import { enableProdMode, provideZoneChangeDetection } from '@angular/core';
import { environment } from './environments/environment';

import { bootstrapApplication } from '@angular/platform-browser';
import { AppComponent } from './app/app.component';
import { provideRouter, withHashLocation } from '@angular/router';
import { provideHttpClient, withInterceptorsFromDi } from '@angular/common/http';
import { provideCharts, withDefaultRegisterables } from 'ng2-charts';
import { routes } from './app/app.module';
import { demoProviders } from './app/demo/demo-providers';

export function getBaseUrl()
{
  if (environment.production)
  {
    return environment.apiUrl ?? "https://localhost";
  }

  // Local backend API dev port (see F1Server.WebApi/Properties/launchSettings.json),
  // not the frontend dev server port (4810, see npm start / README.md).
  return "http://localhost:4812/";
}

if (environment.production)
{
  enableProdMode();
}

bootstrapApplication(AppComponent,
  {
    providers:
    [
      provideZoneChangeDetection(),provideRouter(routes, withHashLocation()),
      provideHttpClient(withInterceptorsFromDi()),
      provideCharts(withDefaultRegisterables()),
      { provide: 'BASE_URL', useFactory: getBaseUrl, deps: [] },
      ...demoProviders
    ]
})
.catch(err => console.error(err));
