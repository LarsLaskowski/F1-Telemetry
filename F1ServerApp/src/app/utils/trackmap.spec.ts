import { DriverStatus } from '../data/enums';
import { LiveCarPositionApiData } from '../data/livepositionsdata_api';
import { TrackShapePointApiData } from '../data/trackshapepointdata_api';
import { TrackMap } from './trackmap';

// Creates a point of the outline
function createPoint(pointIndex: number, positionX: number, positionZ: number): TrackShapePointApiData
{
  return { pointIndex: pointIndex, lapDistance: pointIndex * 5, positionX: positionX, positionY: 0, positionZ: positionZ };
}

// Creates a car of a snapshot
function createCar(arrayIndex: number, driverStatus: DriverStatus, isPlayer = false): LiveCarPositionApiData
{
  return {
    arrayIndex: arrayIndex,
    driverName: 'Driver ' + arrayIndex,
    teamName: 'Ferrari',
    carNumber: arrayIndex + 1,
    carPosition: arrayIndex + 1,
    driverStatus: driverStatus,
    isPlayer: isPlayer,
    positionX: 10 * arrayIndex,
    positionZ: 20 * arrayIndex
  };
}

describe('TrackMap', () =>
{
  const square = [createPoint(0, 0, 0), createPoint(1, 100, 0), createPoint(2, 100, 100), createPoint(3, 0, 100)];

  it('creates a closed path of the outline in the ground plane', () =>
  {
    const geometry = TrackMap.createGeometry(square);

    expect(geometry).not.toBeNull();
    expect(geometry!.path).toBe('M0 0 L100 0 L100 100 L0 100 Z');
  });

  it('keeps a margin around the outline in the view box', () =>
  {
    const geometry = TrackMap.createGeometry(square);

    expect(geometry!.viewBox).toBe('-6 -6 112 112');
  });

  it('scales track width and cars with the size of the outline', () =>
  {
    const geometry = TrackMap.createGeometry(square);

    expect(geometry!.trackWidth).toBeCloseTo(1.2);
    expect(geometry!.carRadius).toBeCloseTo(1.6);
    expect(geometry!.fontSize).toBeCloseTo(1.7);
  });

  it('draws the start/finish line across the first segment', () =>
  {
    const geometry = TrackMap.createGeometry(square);

    expect(geometry!.startFinishLine).toBe('M0 -2.5 L0 2.5');
  });

  it('returns no geometry for less than three points', () =>
  {
    expect(TrackMap.createGeometry(square.slice(0, 2))).toBeNull();
  });

  it('converts the world position of the cars into map coordinates', () =>
  {
    const cars = TrackMap.createCars([createCar(2, DriverStatus.FlyingLap)]);

    expect(cars).toEqual([
      {
        arrayIndex: 2,
        x: 20,
        y: 40,
        label: '3',
        title: 'P3 Driver 2 (Ferrari)',
        color: '#E8002D',
        isPlayer: false
      }
    ]);
  });

  it('hides cars in the garage and draws the player last', () =>
  {
    const cars = TrackMap.createCars([createCar(0, DriverStatus.OnTrack, true), createCar(1, DriverStatus.InGarage), createCar(2, DriverStatus.OutLap)]);

    expect(cars.map(car => car.arrayIndex)).toEqual([2, 0]);
  });

  it('omits unknown position, team and car number', () =>
  {
    const car = { ...createCar(4, DriverStatus.InLap), teamName: '', carPosition: 0, carNumber: 0 };

    const cars = TrackMap.createCars([car]);

    expect(cars[0].title).toBe('Driver 4');
    expect(cars[0].label).toBe('');
  });

  it('orders the legend by position and lists cars without position last', () =>
  {
    const cars = [
      { ...createCar(0, DriverStatus.FlyingLap), carPosition: 0 },
      { ...createCar(1, DriverStatus.InGarage), carPosition: 2 },
      { ...createCar(2, DriverStatus.OnTrack, true), carPosition: 1 }
    ];

    const legend = TrackMap.createLegend(cars);

    expect(legend.map(entry => entry.arrayIndex)).toEqual([2, 1, 0]);
    expect(legend[0]).toEqual(
    {
      arrayIndex: 2,
      label: '3',
      position: 'P1',
      driverName: 'Driver 2',
      teamName: 'Ferrari',
      color: '#E8002D',
      isPlayer: true,
      isInGarage: false
    });
    expect(legend[1].isInGarage).toBe(true);
    expect(legend[2].position).toBe('');
  });

  it('uses the known colors of the teams', () =>
  {
    expect(TrackMap.getTeamColor('Mercedes')).toBe('#27F4D2');
    expect(TrackMap.getTeamColor('Red Bull Racing')).toBe('#3671C6');
    expect(TrackMap.getTeamColor('McLaren 2020')).toBe('#FF8000');
  });

  it('derives a stable color for unknown teams', () =>
  {
    const color = TrackMap.getTeamColor('Custom Team');

    expect(color).toMatch(/^hsl\(\d+, 70%, 55%\)$/);
    expect(TrackMap.getTeamColor('Custom Team')).toBe(color);
    expect(TrackMap.getTeamColor('Another Team')).not.toBe(color);
  });

  it('AC1: gives the RB team the Racing Bulls color', () =>
  {
    expect(TrackMap.getTeamColor('RB')).toBe('#6692FF');
    expect(TrackMap.getTeamColor("RB '24")).toBe('#6692FF');
    expect(TrackMap.getTeamColor("RB '26")).toBe('#6692FF');
  });

  it('AC2: keeps Red Bull Racing apart from RB', () =>
  {
    expect(TrackMap.getTeamColor('Red Bull Racing')).toBe('#3671C6');
    expect(TrackMap.getTeamColor("Red Bull Racing '26")).toBe('#3671C6');
    expect(TrackMap.getTeamColor('Red Bull 2010')).toBe('#3671C6');
    expect(TrackMap.getTeamColor('Herbert Racing')).not.toBe('#6692FF');
  });

  it('AC3: uses the colors of the historic teams', () =>
  {
    expect(TrackMap.getTeamColor('Renault')).toBe('#FFF500');
    expect(TrackMap.getTeamColor('Renault 2006')).toBe('#FFF500');
    expect(TrackMap.getTeamColor('Racing Point')).toBe('#F596C8');
    expect(TrackMap.getTeamColor('Racing Point 2020')).toBe('#F596C8');
    expect(TrackMap.getTeamColor('Toro Rosso')).toBe('#469BFF');
  });

  it('AC5: gives every seeded F1 team a known color', () =>
  {
    const names: string[] = [
      'Mercedes', "Mercedes '26", 'Mercedes 2020', 'Ferrari', "Ferrari '26", 'Ferrari 1976', 'Ferrari 2020',
      'Red Bull Racing', "Red Bull Racing '26", 'Red Bull 2010', 'Red Bull 2020',
      'McLaren', "McLaren '26", 'McLaren 1988', 'McLaren 2020',
      'Aston Martin', "Aston Martin '26", 'Alpine', "Alpine '26",
      'Williams', "Williams '26", 'Williams 1992', 'Williams 2020',
      'Alpha Tauri', "Alpha Tauri '22", 'Alpha Tauri 2020',
      'Alfa Romeo', "Alfa Romeo '22", 'Alfa Romeo 2020',
      'Sauber', "Sauber '24", "Sauber '25", "Audi '26", "Cadillac '26",
      'Haas', "Haas '26", 'Haas 2020',
      'RB', "RB '24", "RB '25", "RB '26",
      'Renault', 'Renault 2006', 'Renault 2020',
      'Racing Point', 'Racing Point 2020', 'Toro Rosso'
    ];

    const fallbacks = names.filter(name => TrackMap.getTeamColor(name).startsWith('hsl('));

    expect(fallbacks).toEqual([]);
  });
});
