import { TrackViewApiData } from "./trackviewdata_api";
import { HttpClient, HttpErrorResponse } from "@angular/common/http";
import { FastestLapOfTrackViewApiData } from "./fastestlapoftrackviewdata_api";
import { FastestLapOfTrackViewData } from "./fastestlapoftrackviewdata";
import { CalculateTimes } from "../utils/calculatetimes";
import { FastestLapSessionType, Formula, matchFastestLapSessionType, matchFormulaType } from "./enums";
import { TrackShapePointApiData } from "./trackshapepointdata_api";
import { TrackMap, TrackMapGeometry } from "../utils/trackmap";

export class TrackViewData
{
  // Fields
  trackName: string = "";
  hasSession: boolean = false;
  trackId: number = 0;
  sessions: number = 0;
  referenceLapTime: string = "";
  imagePath: string = "";
  fastestLaps: Set<FastestLapOfTrackViewData> = new Set();
  isLoadingLaps: boolean = false;

  // Learned outline of the most recent game version, the stored image is shown while there is none
  shape: TrackMapGeometry | null = null;
  
  private httpClient: HttpClient | undefined;
  private baseUrl: string = "";

  // Constructor
  constructor(http: HttpClient, baseUrl: string)
  {
    this.httpClient = http;
    this.baseUrl = baseUrl;
  }

  // Methods
  setTrackApiData(trackData: TrackViewApiData, onUpdate?: () => void)
  {
    if (trackData)
    {
      this.trackId = trackData.trackId;
      this.hasSession = trackData.hasSession;
      this.trackName = trackData.trackName;
      this.sessions = trackData.sessions;
      this.referenceLapTime = trackData.referenceLapTime;

      if (this.trackId > 0)
      {
        // Known gap: the short-layout tracks (Silverstone Short / Texas Short / Suzuka Short,
        // track IDs 23-25) and Hanoi (track ID 26) have no dedicated map artwork yet, so this
        // path resolves to a near-empty placeholder image for those track IDs.
        this.imagePath = "assets/tracks/track-" + this.trackId + ".png";

        if (this.httpClient != null)
        {
          if (trackData.hasShape)
          {
            this.loadShape(this.httpClient, onUpdate);
          }

          this.isLoadingLaps = true;

          this.httpClient.get<FastestLapOfTrackViewApiData[]>(this.baseUrl + 'api/fastestlap/fastestlap/' + this.trackId).subscribe(
          {
            next: (result) =>
            {
              result.forEach((lapData) =>
              {
                let viewData = new FastestLapOfTrackViewData();

                viewData.formulaType = matchFormulaType(lapData.formulaType as Formula);
                viewData.sessionLapType = matchFastestLapSessionType(lapData.lapSessionType as FastestLapSessionType);
                viewData.driverName = lapData.driverName;
                viewData.gameVersionName = lapData.gameVersionName;
                viewData.lapTime = CalculateTimes.matchTimeOutput(lapData.lapTime);
                viewData.referenceTime = CalculateTimes.matchTimeOutput(lapData.referenceTime);
                viewData.diffReference = CalculateTimes.matchTimeDiffOutput(lapData.diffReference);

                this.fastestLaps.add(viewData);
              });

              onUpdate?.();
            },
            error: (err) => { console.log(err); },
            complete: () =>
            {
              this.isLoadingLaps = false;

              onUpdate?.();
            }
          });
        }
      }
    }
  }

  // Loads the learned outline of the most recent game version, a track that was not learned yet keeps its image
  private loadShape(httpClient: HttpClient, onUpdate?: () => void)
  {
    httpClient.get<TrackShapePointApiData[]>(this.baseUrl + 'api/tracks/track/' + this.trackId + '/shape').subscribe(
    {
      next: (points) =>
      {
        this.shape = TrackMap.createGeometry(points ?? []);

        onUpdate?.();
      },
      error: (err: HttpErrorResponse) =>
      {
        if (err.status !== 404)
        {
          console.log(err);
        }
      }
    });
  }
}
