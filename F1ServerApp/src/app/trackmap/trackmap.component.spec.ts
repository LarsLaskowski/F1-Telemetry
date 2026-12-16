import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { BehaviorSubject } from 'rxjs';

import { DriverStatus } from '../data/enums';
import { LivePositionsApiData } from '../data/livepositionsdata_api';
import { TrackShapePointApiData } from '../data/trackshapepointdata_api';
import { SignalrService } from '../services/signalr.service';
import { TrackMapComponent } from './trackmap.component';

// SignalR service providing the snapshots of the tests
class FakeSignalrService
{
  public readonly livePositions = new BehaviorSubject<LivePositionsApiData | null>(null);
  public readonly livePositions$ = this.livePositions.asObservable();
  public subscribers = 0;

  public subscribeLivePositions(): void
  {
    this.subscribers++;
  }

  public unsubscribeLivePositions(): void
  {
    this.subscribers--;
  }
}

// Creates a snapshot with a car on track, a car in the garage and the player
function createSnapshot(trackDbId: number, positionX: number): LivePositionsApiData
{
  const car = { driverName: 'Driver', teamName: 'Mercedes', carNumber: 44, carPosition: 1, isPlayer: false, positionX: positionX, positionZ: 50 };

  return {
    sessionDbId: 1,
    trackDbId: trackDbId,
    gameVersionDbId: 3,
    sessionTime: 10,
    frameIdentifier: 20,
    cars: [
      { ...car, arrayIndex: 0, driverStatus: DriverStatus.FlyingLap },
      { ...car, arrayIndex: 1, driverStatus: DriverStatus.InGarage },
      { ...car, arrayIndex: 2, driverStatus: DriverStatus.OnTrack, isPlayer: true, carNumber: 7 }
    ]
  };
}

const points: TrackShapePointApiData[] = [
  { pointIndex: 0, lapDistance: 0, positionX: 0, positionY: 0, positionZ: 0 },
  { pointIndex: 1, lapDistance: 5, positionX: 100, positionY: 0, positionZ: 0 },
  { pointIndex: 2, lapDistance: 10, positionX: 100, positionY: 0, positionZ: 100 }
];

describe('TrackMapComponent', () =>
{
  let fixture: ComponentFixture<TrackMapComponent>;
  let signalrService: FakeSignalrService;
  let httpTesting: HttpTestingController;

  beforeEach(() =>
  {
    signalrService = new FakeSignalrService();

    TestBed.configureTestingModule(
    {
      imports: [TrackMapComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: SignalrService, useValue: signalrService },
        { provide: 'BASE_URL', useValue: 'http://server/' }
      ]
    });

    httpTesting = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(TrackMapComponent);
    fixture.detectChanges();
  });

  afterEach(() =>
  {
    vi.restoreAllMocks();
    httpTesting.verify();
  });

  // Text of the info line shown instead of the map
  function getInfo(): string
  {
    return (fixture.nativeElement as HTMLElement).querySelector('.track-map-info')?.textContent?.trim() ?? '';
  }

  it('subscribes to the live positions and waits for them', () =>
  {
    expect(signalrService.subscribers).toBe(1);
    expect(getInfo()).toBe('Waiting for live positions...');
  });

  it('loads the outline of the track and draws the cars on track', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    fixture.detectChanges();

    expect(getInfo()).toBe('Loading the track map...');

    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    const element = fixture.nativeElement as HTMLElement;
    const cars = Array.from(element.querySelectorAll<SVGGElement>('g.track-car'));

    expect(element.querySelector('path.track-outline')?.getAttribute('d')).toBe('M0 0 L100 0 L100 100 Z');
    expect(cars.length).toBe(2);
    expect(cars[0].style.transform).toBe('translate(25px, 50px)');
    expect(cars[0].querySelector('title')?.textContent).toBe('P1 Driver (Mercedes)');
    expect(cars[1].classList).toContain('track-car-player');
    expect(cars[1].querySelector('text')?.textContent).toBe('7');
  });

  it('moves the cars with every snapshot without loading the outline again', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();

    signalrService.livePositions.next(createSnapshot(7, 40));
    fixture.detectChanges();

    const car = (fixture.nativeElement as HTMLElement).querySelector<SVGGElement>('g.track-car');

    httpTesting.expectNone('http://server/api/tracks/track/7/shape/3');
    expect(car?.style.transform).toBe('translate(40px, 50px)');
  });

  it('loads the outline again when the track changes', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();

    signalrService.livePositions.next(createSnapshot(8, 25));

    const request = httpTesting.expectOne('http://server/api/tracks/track/8/shape/3');

    expect(request.request.method).toBe('GET');
    request.flush(points);
  });

  it('reports an outline that is not learned yet and requests it again after the retry delay', async () =>
  {
    const now = vi.spyOn(Date, 'now').mockReturnValue(1000);

    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(getInfo()).toBe('The track map is learned during the first laps of this session.');

    now.mockReturnValue(1000 + TrackMapComponent.retryDelay - 1);
    signalrService.livePositions.next(createSnapshot(7, 30));

    httpTesting.expectNone('http://server/api/tracks/track/7/shape/3');

    now.mockReturnValue(1000 + TrackMapComponent.retryDelay);
    signalrService.livePositions.next(createSnapshot(7, 35));

    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('path.track-outline')).not.toBeNull();
  });

  // Requests the outline again after the retry delay and returns the pending request
  function requestOutlineAgain(now: ReturnType<typeof vi.spyOn>): ReturnType<HttpTestingController['expectOne']>
  {
    // Time stays below a second retry delay while the request is pending (a further snapshot would cancel it)
    now.mockReturnValue(1000 + TrackMapComponent.retryDelay);
    signalrService.livePositions.next(createSnapshot(7, 35));
    fixture.detectChanges();

    return httpTesting.expectOne('http://server/api/tracks/track/7/shape/3');
  }

  // Acceptance criterion AC1
  it('keeps the not learned text while the outline is requested again', async () =>
  {
    const now = vi.spyOn(Date, 'now').mockReturnValue(1000);

    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();

    const request = requestOutlineAgain(now);

    expect(getInfo()).toBe('The track map is learned during the first laps of this session.');

    request.flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('path.track-outline')).not.toBeNull();
  });

  // Acceptance criterion AC1
  it('keeps the failure text while the outline is requested again', async () =>
  {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);

    const now = vi.spyOn(Date, 'now').mockReturnValue(1000);

    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    const request = requestOutlineAgain(now);

    expect(getInfo()).toBe('The track map could not be loaded.');

    request.flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('path.track-outline')).not.toBeNull();
  });

  // Acceptance criterion AC2
  it('shows the loading text when the track changes after an outline that is not learned', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(getInfo()).toBe('The track map is learned during the first laps of this session.');

    signalrService.livePositions.next(createSnapshot(8, 25));
    fixture.detectChanges();

    expect(getInfo()).toBe('Loading the track map...');

    httpTesting.expectOne('http://server/api/tracks/track/8/shape/3').flush(points);
  });

  // Acceptance criterion AC2
  it('shows the loading text for the first snapshot after a cleared one following an outline that is not learned', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();

    signalrService.livePositions.next(null);
    fixture.detectChanges();

    expect(getInfo()).toBe('Waiting for live positions...');

    signalrService.livePositions.next(createSnapshot(7, 25));
    fixture.detectChanges();

    expect(getInfo()).toBe('Loading the track map...');

    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
  });

  it('reports a failed request', async () =>
  {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);

    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(null, { status: 500, statusText: 'Server Error' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(getInfo()).toBe('The track map could not be loaded.');
  });

  it('ignores snapshots without known track', () =>
  {
    signalrService.livePositions.next(createSnapshot(0, 25));
    fixture.detectChanges();

    httpTesting.expectNone(() => true);
    expect(getInfo()).toBe('Waiting for live positions...');
  });

  // Shows the outline with the cars of a snapshot
  async function showMap(): Promise<HTMLElement>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));
    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    return fixture.nativeElement as HTMLElement;
  }

  // Acceptance criterion AC3
  it('removes the cars and the outline and waits when the snapshot is cleared', async () =>
  {
    const element = await showMap();

    expect(element.querySelectorAll('g.track-car').length).toBe(2);

    signalrService.livePositions.next(null);
    fixture.detectChanges();

    httpTesting.expectNone(() => true);
    expect(element.querySelectorAll('g.track-car').length).toBe(0);
    expect(element.querySelector('path.track-outline')).toBeNull();
    expect(element.querySelector('.track-legend')).toBeNull();
    expect(getInfo()).toBe('Waiting for live positions...');
  });

  // Acceptance criterion AC3
  it('drops a pending outline request when the snapshot is cleared', async () =>
  {
    signalrService.livePositions.next(createSnapshot(7, 25));

    const request = httpTesting.expectOne('http://server/api/tracks/track/7/shape/3');

    signalrService.livePositions.next(null);
    fixture.detectChanges();

    expect(request.cancelled).toBe(true);
    expect(getInfo()).toBe('Waiting for live positions...');

    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('path.track-outline')).toBeNull();
    expect(getInfo()).toBe('Waiting for live positions...');
  });

  // Acceptance criterion AC4
  it('loads the outline again after a cleared snapshot on the same track', async () =>
  {
    await showMap();

    signalrService.livePositions.next(null);
    signalrService.livePositions.next(createSnapshot(7, 30));

    httpTesting.expectOne('http://server/api/tracks/track/7/shape/3').flush(points);
    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('path.track-outline')).not.toBeNull();
  });

  it('lists every driver in the legend ordered by position', async () =>
  {
    const element = await showMap();
    const entries = Array.from(element.querySelectorAll<HTMLLIElement>('li.track-legend-entry'));

    expect(entries.length).toBe(3);
    expect(entries.map(entry => entry.querySelector('.track-legend-name')?.textContent)).toEqual(['Driver', 'Driver', 'Driver']);
    expect(entries[0].querySelector('.track-legend-position')?.textContent).toBe('P1');
    expect(entries[1].classList).toContain('track-legend-garage');
    expect(entries[1].querySelector('.track-legend-team')?.textContent).toBe('In garage');
    expect(entries[2].querySelector('.track-legend-dot')?.classList).toContain('track-legend-player');
  });

  it('highlights the car of a hovered legend entry on the map', async () =>
  {
    const element = await showMap();
    const playerEntry = element.querySelectorAll<HTMLLIElement>('li.track-legend-entry')[2];

    playerEntry.dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();

    const activeCar = element.querySelector<SVGGElement>('g.track-car-active');

    expect(activeCar?.querySelector('text')?.textContent).toBe('7');
    expect(activeCar?.style.transform).toBe('translate(25px, 50px) scale(' + TrackMapComponent.highlightScale + ')');
    expect(element.querySelector('svg')?.classList).toContain('track-map-highlighting');
    expect(element.querySelector('g.track-car-highlight')).not.toBeNull();
    expect(playerEntry.classList).toContain('track-legend-active');

    playerEntry.dispatchEvent(new MouseEvent('mouseleave'));
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-active')).toBeNull();
    expect(element.querySelector('g.track-car-highlight')).toBeNull();
  });

  // Acceptance criterion AC3
  it('makes every legend entry focusable', async () =>
  {
    const element = await showMap();
    const entries = Array.from(element.querySelectorAll<HTMLLIElement>('li.track-legend-entry'));

    expect(entries.length).toBe(3);
    expect(entries.map(entry => entry.getAttribute('tabindex'))).toEqual(['0', '0', '0']);
  });

  // Acceptance criterion AC3
  it('highlights the car of a focused legend entry on the map', async () =>
  {
    const element = await showMap();
    const playerEntry = element.querySelectorAll<HTMLLIElement>('li.track-legend-entry')[2];

    playerEntry.dispatchEvent(new FocusEvent('focus'));
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-active text')?.textContent).toBe('7');
    expect(element.querySelector('svg')?.classList).toContain('track-map-highlighting');
    expect(element.querySelector('g.track-car-highlight')).not.toBeNull();
    expect(playerEntry.classList).toContain('track-legend-active');

    playerEntry.dispatchEvent(new FocusEvent('blur'));
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-active')).toBeNull();
    expect(element.querySelector('g.track-car-highlight')).toBeNull();
    expect(playerEntry.classList).not.toContain('track-legend-active');
  });

  it('highlights the car selected from outside, a hovered legend entry takes precedence', async () =>
  {
    const element = await showMap();

    fixture.componentRef.setInput('highlightedCar', 0);
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-active title')?.textContent).toBe('P1 Driver (Mercedes)');

    element.querySelectorAll<HTMLLIElement>('li.track-legend-entry')[2].dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-active text')?.textContent).toBe('7');
  });

  it('draws no highlight for a car in the garage', async () =>
  {
    const element = await showMap();

    fixture.componentRef.setInput('highlightedCar', 1);
    fixture.detectChanges();

    expect(element.querySelector('g.track-car-highlight')).toBeNull();
    expect(element.querySelector('svg')?.classList).not.toContain('track-map-highlighting');
    expect(element.querySelectorAll('li.track-legend-entry')[1].classList).toContain('track-legend-active');
  });

  it('unsubscribes from the live positions when destroyed', () =>
  {
    fixture.destroy();

    expect(signalrService.subscribers).toBe(0);
  });
});
