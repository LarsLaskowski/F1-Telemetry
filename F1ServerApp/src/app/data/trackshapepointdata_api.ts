// Point of the learned track outline, one point every 5 meters starting at the start/finish line
export interface TrackShapePointApiData
{
  pointIndex: number;
  lapDistance: number;
  positionX: number;
  positionY: number;
  positionZ: number;
}
