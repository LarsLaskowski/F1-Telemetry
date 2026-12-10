import { HttpClient } from "@angular/common/http";
import { ChampionshipViewApiData } from "./championshipdata_api";
import { TrackViewApiData } from "./trackviewdata_api";
import { ChampionshipTrackViewData } from "./championshiptrackviewdata";
import { ChampionshipTrackViewApiData } from "./championshiptrackdata_api";

// Names of the championship modes by the value the API returns
const CHAMPIONSHIP_MODE_NAMES: ReadonlyMap<number, string> = new Map<number, string>(
[
  [ 0, 'Career' ],
  [ 1, 'My team' ],
  [ 2, 'Solo championship' ]
]);

export class ChampionshipViewData
{
  championshipData: ChampionshipViewApiData | undefined;
  championshipName: string = "";
  championshipId: number = 0;
  isLoadingTracks: boolean = false;
  isTracksLoaded: boolean = false;
  tracks: ChampionshipTrackViewData[] = [];
  httpClient: HttpClient | undefined;
  serviceUrl: string = "";

  // Constructor
  constructor(http: HttpClient, serviceUrl: string)
  {
    this.httpClient = http;
    this.serviceUrl = serviceUrl;
  }

  setChampionshipData(championshipData: ChampionshipViewApiData)
  {
    if (championshipData)
    {
      this.championshipData = championshipData;
      this.championshipId = championshipData.championshipId;

      // Build display name of championship: game version, mode (when it is a known one) and season
      const modeName = CHAMPIONSHIP_MODE_NAMES.get(championshipData.mode);

      this.championshipName = championshipData.gameVersionName
                              + (modeName == undefined ? '' : ' - ' + modeName)
                              + ' - Season ' + championshipData.number;
    }
  }

  loadTracks(): Promise<void>
  {
    return new Promise((resolve) =>
    {
      if (this.isTracksLoaded == false)
      {
        if (this.championshipData)
        {
          const tracks = this.championshipData.tracks ?? [];

          if (tracks.length == 0)
          {
            this.tracks = [];
            this.isTracksLoaded = true;

            resolve();

            return;
          }

          this.isLoadingTracks = true;

          this.loadTracksInternal(tracks).then(() =>
          {
            this.isTracksLoaded = true;
            this.isLoadingTracks = false;

            resolve();
          });
        }
        else
        {
          resolve();
        }
      }
      else
      {
        resolve();
      }
    });
  }

  private loadTracksInternal(tracks: ChampionshipTrackViewApiData[]): Promise<void>
  {
    this.tracks = [];

    // Every response is written to the place of its track in the API order, whatever order the responses arrive in
    const loadedTracks: (ChampionshipTrackViewData | undefined)[] = new Array(tracks.length).fill(undefined);

    return new Promise((resolve) =>
    {
      let countTracks = tracks.length;
      let tracksLoaded = 0;

      const trackDone = () =>
      {
        ++tracksLoaded;

        if (tracksLoaded == countTracks)
        {
          // Tracks that failed to load leave an empty place
          this.tracks = loadedTracks.filter((loadedTrack): loadedTrack is ChampionshipTrackViewData => loadedTrack != undefined);

          resolve();
        }
      };

      tracks.forEach((track, trackIndex) =>
      {
        if (this.httpClient != null)
        {
          this.httpClient.get<TrackViewApiData>(this.serviceUrl + 'api/tracks/track/' + track.championshipTrackId).subscribe(
          {
            next: (result) =>
            {
              let championshipTrack = new ChampionshipTrackViewData();

              championshipTrack.trackId = result.trackId;
              championshipTrack.trackName = result.trackName;
              championshipTrack.trackNumber = result.trackNumber;
              championshipTrack.qualifyingPosition = track.qualifyingPosition;
              championshipTrack.sprintQualifyingPosition = track.sprintQualifyingPosition;
              championshipTrack.sprintPosition = track.sprintPosition;
              championshipTrack.racePosition = track.racePosition;
              championshipTrack.racePoints = track.racePoints;
              championshipTrack.sprintPoints = track.sprintPoints;
              championshipTrack.qualifyingDifficulty = track.qualifyingDifficulty;
              championshipTrack.sprintQualifyingDifficulty = track.sprintQualifyingDifficulty;
              championshipTrack.sprintDifficulty = track.sprintDifficulty;
              championshipTrack.raceDifficulty = track.raceDifficulty;

              loadedTracks[trackIndex] = championshipTrack;
            },
            complete: () =>
            {
              console.info("Track " + track.championshipTrackId + " loaded!");

              trackDone();
            },
            error: (err) =>
            {
              console.error(err);

              trackDone();
            }
          });
        }
        else
        {
          resolve();
        }
      });
    });
  }
}
