import { ChangeDetectorRef, Component, Inject, OnDestroy } from '@angular/core';
import { HttpClient } from '@angular/common/http';

import { TrackViewApiData } from '../data/trackviewdata_api';
import { TrackViewData } from '../data/trackviewdata';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatCardContent, MatCardHeader, MatCardTitle, MatCardSubtitle, MatCardTitleGroup, MatCard } from '@angular/material/card';
import { MatSlideToggle, MatSlideToggleChange } from '@angular/material/slide-toggle';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { NotificationService } from '../services/notification.service';

@Component(
 {
    imports: [
    MatProgressSpinnerModule,
    MatCardContent,
    MatCardHeader,
    MatCardTitleGroup,
    MatCardSubtitle,
    MatCardTitle,
    MatCard,
    MatSlideToggle,
    RouterLink
],
  selector: 'app-tracks',
  templateUrl: './tracks.component.html',
  styleUrls: ['./tracks.component.css']
})

export class TracksComponent implements OnDestroy
{
  private readonly http!: HttpClient;
  private readonly apiUrl!: string;
  onlyTracksWithSessions = true;
  withReferenceTime = false;
  public tracks: Set<TrackViewData> = new Set();
  private loadSubscription: Subscription | undefined;

  constructor(http: HttpClient, @Inject('BASE_URL') baseUrl: string, private readonly changeDetector: ChangeDetectorRef, private readonly notificationService: NotificationService)
  {
    this.apiUrl = baseUrl;
    this.http = http;

    this.loadTracks();
  }

  ngOnDestroy(): void
  {
    this.loadSubscription?.unsubscribe();
  }

  loadTracks()
  {
    if (this.http != null)
    {
      this.loadSubscription?.unsubscribe();

      this.loadSubscription = this.http.get<TrackViewApiData[]>(this.apiUrl + 'api/tracks').subscribe(
      {
        next: (result) =>
        {
          const shownTracks = new Set<TrackViewData>();
          const shownApiData = result.filter(trackData => this.onlyTracksWithSessions == false || trackData.hasSession);

          shownApiData.forEach((trackData) =>
          {
            const trackViewData = new TrackViewData(this.http, this.apiUrl);

            trackViewData.setTrackApiData(trackData, () => this.changeDetector.markForCheck());

            shownTracks.add(trackViewData);
          });

          this.tracks = shownTracks;

          this.changeDetector.markForCheck();
        },
        error: (err) =>
        {
          console.error(err);
          this.notificationService.showError('Failed to load tracks.');
        }
      });
    }
  }

  trackIsLoadingLaps(track: TrackViewData): boolean
  {
    let isLoading = false;

    if (track != null)
    {
      isLoading = track.isLoadingLaps;
    }

    return isLoading;
  }

  trackSessionToggled(event: MatSlideToggleChange)
  {
    this.onlyTracksWithSessions = event.checked;

    if (event.checked)
    {
      this.withReferenceTime = false;
    }

    this.loadTracks();
  }

  trackReferenceTimeToggled(event: MatSlideToggleChange)
  {
    this.withReferenceTime = event.checked;

    this.loadTracks();
  }
}
