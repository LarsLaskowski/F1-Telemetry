import { HTTP_INTERCEPTORS } from '@angular/common/http';
import { Provider } from '@angular/core';

import { SignalrService } from '../services/signalr.service';
import { DemoApiInterceptor } from './demo-api.interceptor';
import { DemoSignalrService } from './demo-signalr.service';

// Providers of the demo build, the API and the live hub are served from the recorded demo data
export const demoProviders: Provider[] =
[
  { provide: HTTP_INTERCEPTORS, useClass: DemoApiInterceptor, multi: true },
  { provide: SignalrService, useClass: DemoSignalrService }
];
