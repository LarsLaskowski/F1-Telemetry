import { ChangeDetectorRef, Component, Inject } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';

import { MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { ChampionshipCreateData } from '../data/championshipcreatedata';
import { GameViewApiData } from '../data/gameviewdata_api';
import { TrackData } from '../data/trackdata';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatIcon } from '@angular/material/icon';
import { MatCheckbox } from '@angular/material/checkbox';
import { MatOption } from '@angular/material/core';
import { MatFormField, MatLabel, MatSelect, MatSelectChange } from '@angular/material/select';
import { MatButton } from '@angular/material/button';
import { getTrackOrderForYear, parseGameVersionYear } from '../data/track-order';
import { NotificationService } from '../services/notification.service';
import { LoggerService } from '../services/logger.service';

@Component(
  {
    imports: [MatProgressSpinnerModule, MatIcon, MatCheckbox, MatOption, MatSelect, MatLabel, MatFormField, MatButton],
    selector: 'app-createchampionship',
    templateUrl: './createchampionship.component.html',
    styleUrls: ['./createchampionship.component.css']
  })

export class CreateChampionshipComponent
{
  games: Set<GameViewApiData> = new Set();
  tracks: Map<number, TrackData> = new Map();
  gameTracks: Set<TrackData> = new Set();
  selectedGame: GameViewApiData | undefined;
  careerMode: number = -1;
  isCreating: boolean = false;
  isCreated: boolean = false;
  isCreateable: boolean = false;

  constructor(public http: HttpClient, @Inject('BASE_URL') public serviceUrl: string, @Inject(MAT_DIALOG_DATA) public data: unknown, public dialogRef: MatDialogRef<CreateChampionshipComponent>, private readonly changeDetector: ChangeDetectorRef, private readonly notificationService: NotificationService, private readonly logger: LoggerService)
  {
    this.loadGames();

    // insert all available tracks
    this.tracks.set(0, new TrackData(0, "Melbourne"));
    this.tracks.set(1, new TrackData(1, "Paul Ricard"));
    this.tracks.set(2, new TrackData(2, "Shanghai"));
    this.tracks.set(3, new TrackData(3, "Sakhir (Bahrain)"));
    this.tracks.set(4, new TrackData(4, "Catalunya"));
    this.tracks.set(5, new TrackData(5, "Monaco"));
    this.tracks.set(6, new TrackData(6, "Montreal"));
    this.tracks.set(7, new TrackData(7, "Silverstone"));
    this.tracks.set(8, new TrackData(8, "Hockenheim"));
    this.tracks.set(9, new TrackData(9, "Hungaroring"));
    this.tracks.set(10, new TrackData(10, "Spa"));
    this.tracks.set(11, new TrackData(11, "Monza"));
    this.tracks.set(12, new TrackData(12, "Singapore"));
    this.tracks.set(13, new TrackData(13, "Suzuka"));
    this.tracks.set(14, new TrackData(14, "Abu Dhabi"));
    this.tracks.set(15, new TrackData(15, "Texas"));
    this.tracks.set(16, new TrackData(16, "Brazil"));
    this.tracks.set(17, new TrackData(17, "Austria"));
    this.tracks.set(18, new TrackData(18, "Sochi"));
    this.tracks.set(19, new TrackData(19, "Mexico"));
    this.tracks.set(20, new TrackData(20, "Baku (Azerbaijan)"));
    this.tracks.set(25, new TrackData(25, "Hanoi"));
    this.tracks.set(26, new TrackData(26, "Zandvoort"));
    this.tracks.set(27, new TrackData(27, "Imola"));
    this.tracks.set(28, new TrackData(28, "Portim\u00e3o"));
    this.tracks.set(29, new TrackData(29, "Jeddah"));
    this.tracks.set(30, new TrackData(30, "Miami"));
    this.tracks.set(31, new TrackData(31, "Las Vegas"));
    this.tracks.set(32, new TrackData(32, "Losail"));
    this.tracks.set(42, new TrackData(42, "Madrid"));

    this.adjustTracks();

    this.checkIsCreateable();
  }

  loadGames()
  {
    if (this.http != null)
    {
      this.games.clear();

      this.http.get<GameViewApiData[]>(this.serviceUrl + 'api/games').subscribe(
      {
        next: (result) =>
        {
          this.logger.log("Games found: " + result.length)

          result.forEach((gameData) =>
          {
            this.games.add(gameData);
          });

          this.changeDetector.markForCheck();
        },
        error: (err) =>
        {
          console.error(err);
          this.notificationService.showError('Failed to load games.');
        }
      });
    }
  }

  onGameChanged(event: MatSelectChange)
  {
    this.adjustTracks();

    this.checkIsCreateable();
  }

  onCareerModeChanged(event: MatSelectChange)
  {
    this.checkIsCreateable();
  }

  onTrackSelected(checked: boolean, idx?: number)
  {
    if (idx != null)
    {
      let track = this.tracks.get(idx);

      this.logger.log("selected track index: " + idx);

      if (track != undefined)
      {
        track.selected = checked;

        this.logger.log("selected track: " + track.name);
      }

      this.checkIsCreateable();
    }
  }

  adjustTracks()
  {
    this.gameTracks.clear();

    if (this.selectedGame != undefined)
    {
      const gameYear = parseGameVersionYear(this.selectedGame.gameVersion);

      if (gameYear != undefined)
      {
        this.addTracksToGame(getTrackOrderForYear(gameYear));
      }
    }
  }

  addTracksToGame(tracks: readonly number[])
  {
    tracks.forEach(trackId =>
    {
      let track = this.tracks.get(trackId);

      if (track != undefined)
      {
        this.gameTracks.add(track);
      }
    });
  }

  checkIsCreateable()
  {
    let isCreateable = false;

    if (this.selectedGame != undefined && this.careerMode > -1)
    {
      let tracksSelected = 0;

      this.gameTracks.forEach(track =>
      {
        if (track.selected)
        {
          tracksSelected += 1;
        }
      });

      if (tracksSelected >= 6)
      {
        isCreateable = true;
      }
    }

    this.isCreateable = isCreateable;
  }

  createChampionship()
  {
    if (this.http != null && this.selectedGame != null)
    {
      this.isCreating = true;

      let createData = new ChampionshipCreateData();

      createData.gameVersionId = this.selectedGame.id;
      createData.mode = this.careerMode;

      // Only the ticked tracks of the calendar of the chosen game version are sent, in calendar order
      this.gameTracks.forEach(track =>
      {
        if (track.selected == true)
        {
          createData.tracks.push(track.index);
        }
      })

      const headers = new HttpHeaders().set('Content-Type','application/json')

      this.http.post<boolean>(this.serviceUrl + 'api/championship/createchampionship', JSON.stringify(createData), { headers }).subscribe(
      {
        next: (result) =>
        {
          this.isCreated = result;
          this.isCreating = false;

          this.changeDetector.markForCheck();
        },
        error: (err) =>
        {
          console.error(err);

          this.isCreating = false;
          this.notificationService.showError('Failed to create championship.');
          this.changeDetector.markForCheck();
        },
        complete: () =>
        {
          if (this.isCreated)
          {
            this.dialogRef.close(true);
          }
        }
      });
    }
  }
}
