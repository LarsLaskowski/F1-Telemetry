import { DriverStatus } from '../data/enums';
import { LiveCarPositionApiData } from '../data/livepositionsdata_api';
import { TrackShapePointApiData } from '../data/trackshapepointdata_api';

// Geometry of a track outline drawn as SVG, the coordinates are meters of the game world
export interface TrackMapGeometry
{
  viewBox: string;
  path: string;
  startFinishLine: string;
  trackWidth: number;
  carRadius: number;
  fontSize: number;
}

// Car drawn on the track map
export interface TrackMapCar
{
  arrayIndex: number;
  x: number;
  y: number;
  label: string;
  title: string;
  color: string;
  isPlayer: boolean;
}

// Entry of the driver legend next to the map
export interface TrackMapLegendEntry
{
  arrayIndex: number;
  label: string;
  position: string;
  driverName: string;
  teamName: string;
  color: string;
  isPlayer: boolean;
  isInGarage: boolean;
}

// Known team colors, matched by a part of the team name as it is stored in the database
const teamColors: ReadonlyArray<[string, string]> =
[
  ['mercedes', '#27F4D2'],
  ['ferrari', '#E8002D'],
  ['red bull', '#3671C6'],
  ['mclaren', '#FF8000'],
  ['aston martin', '#229971'],
  ['alpine', '#0093CC'],
  ['williams', '#64C4FF'],
  ['alpha tauri', '#6692FF'],
  ['alphatauri', '#6692FF'],
  ['racing bulls', '#6692FF'],
  ['visa cash app', '#6692FF'],
  ['alfa romeo', '#52E252'],
  ['sauber', '#52E252'],
  ['audi', '#F50537'],
  ['haas', '#B6BABD'],
  ['cadillac', '#AAAAAD'],
  ['renault', '#FFF500'],
  ['racing point', '#F596C8'],
  ['toro rosso', '#469BFF']
];

export class TrackMap
{
  // Share of the larger side of the outline that is kept free around the track
  public static readonly padding = 0.06;

  // Builds the SVG geometry of the closed outline
  public static createGeometry(points: ReadonlyArray<TrackShapePointApiData>): TrackMapGeometry | null
  {
    if (points.length < 3)
    {
      return null;
    }

    const svgPoints = points.map(point => TrackMap.toSvg(point.positionX, point.positionZ));
    const minX = Math.min(...svgPoints.map(point => point.x));
    const maxX = Math.max(...svgPoints.map(point => point.x));
    const minY = Math.min(...svgPoints.map(point => point.y));
    const maxY = Math.max(...svgPoints.map(point => point.y));
    const size = Math.max(maxX - minX, maxY - minY, 1);
    const margin = size * TrackMap.padding;

    const path = svgPoints.map((point, index) => (index === 0 ? 'M' : 'L') + TrackMap.format(point.x) + ' ' + TrackMap.format(point.y))
                          .join(' ') + ' Z';

    return {
      viewBox: [minX - margin, minY - margin, maxX - minX + (2 * margin), maxY - minY + (2 * margin)].map(TrackMap.format).join(' '),
      path: path,
      startFinishLine: TrackMap.createStartFinishLine(svgPoints[0], svgPoints[1], size * 0.025),
      trackWidth: size * 0.012,
      carRadius: size * 0.016,
      fontSize: size * 0.017
    };
  }

  // Converts the live positions into the cars drawn on the map, cars in the garage are not shown and the car of the
  // player is drawn last, so it stays visible on top of the others
  public static createCars(cars: ReadonlyArray<LiveCarPositionApiData>): TrackMapCar[]
  {
    return cars.filter(car => car.driverStatus !== DriverStatus.InGarage)
               .map(car =>
               {
                 const position = TrackMap.toSvg(car.positionX, car.positionZ);
                 const team = car.teamName ? ' (' + car.teamName + ')' : '';
                 const place = car.carPosition > 0 ? 'P' + car.carPosition + ' ' : '';

                 return {
                   arrayIndex: car.arrayIndex,
                   x: position.x,
                   y: position.y,
                   label: car.carNumber > 0 ? car.carNumber.toString() : '',
                   title: place + car.driverName + team,
                   color: TrackMap.getTeamColor(car.teamName),
                   isPlayer: car.isPlayer
                 };
               })
               .sort((first, second) => Number(first.isPlayer) - Number(second.isPlayer));
  }

  // Creates the driver legend ordered by the position in the session, cars without position follow by car index.
  // Cars in the garage are listed as well, they are only not drawn on the map
  public static createLegend(cars: ReadonlyArray<LiveCarPositionApiData>): TrackMapLegendEntry[]
  {
    const order = (car: LiveCarPositionApiData) => car.carPosition > 0 ? car.carPosition : 1000 + car.arrayIndex;

    return [...cars].sort((first, second) => order(first) - order(second))
                    .map(car => (
                    {
                      arrayIndex: car.arrayIndex,
                      label: car.carNumber > 0 ? car.carNumber.toString() : '',
                      position: car.carPosition > 0 ? 'P' + car.carPosition : '',
                      driverName: car.driverName,
                      teamName: car.teamName,
                      color: TrackMap.getTeamColor(car.teamName),
                      isPlayer: car.isPlayer,
                      isInGarage: car.driverStatus === DriverStatus.InGarage
                    }));
  }

  // Color of a team, unknown teams get a stable color derived from their name
  public static getTeamColor(teamName: string): string
  {
    const name = (teamName ?? '').toLowerCase();

    if (name === 'rb' || name.startsWith('rb ') || name.startsWith("rb'"))
    {
      return '#6692FF';
    }

    const knownColor = teamColors.find(([part]) => name.includes(part));

    if (knownColor)
    {
      return knownColor[1];
    }

    let hash = 0;

    for (const character of name)
    {
      hash = ((hash * 31) + character.charCodeAt(0)) % 360;
    }

    return 'hsl(' + hash + ', 70%, 55%)';
  }

  // Converts world coordinates of the game into SVG coordinates. Z is taken over as it is: inverting it would mirror
  // the track, which shows in the direction of travel, e.g. Silverstone would be driven counter-clockwise
  public static toSvg(positionX: number, positionZ: number): { x: number; y: number }
  {
    return { x: positionX, y: positionZ };
  }

  // Short line across the track at the first point of the outline
  private static createStartFinishLine(start: { x: number; y: number }, next: { x: number; y: number }, halfLength: number): string
  {
    const directionX = next.x - start.x;
    const directionY = next.y - start.y;
    const length = Math.hypot(directionX, directionY) || 1;
    const normalX = -directionY / length * halfLength;
    const normalY = directionX / length * halfLength;

    return 'M' + TrackMap.format(start.x - normalX) + ' ' + TrackMap.format(start.y - normalY)
           + ' L' + TrackMap.format(start.x + normalX) + ' ' + TrackMap.format(start.y + normalY);
  }

  // Formats a coordinate with one decimal, which is a precision of 10 centimeters
  private static format(value: number): string
  {
    return (Math.round(value * 10) / 10).toString();
  }
}
