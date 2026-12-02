import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { firstValueFrom } from 'rxjs';

import { SignalrService } from '../services/signalr.service';
import { DemoHubConnection } from './demo-hub-connection';
import { DemoRecording } from './demorecording';

// Path of the recorded live session written by the demo exporter, relative to the base URL
export const DemoRecordingPath = 'demo-data/live/recording.json';

// SignalR service of the demo, the live session is replayed from a recording instead of being received from the hub
@Injectable()
export class DemoSignalrService extends SignalrService
{
  private readonly http = inject(HttpClient);

  protected override createConnection(baseUrl: string): signalR.HubConnection
  {
    const connection = new DemoHubConnection(() => firstValueFrom(this.http.get<DemoRecording>(baseUrl + DemoRecordingPath)));

    return connection as unknown as signalR.HubConnection;
  }
}
