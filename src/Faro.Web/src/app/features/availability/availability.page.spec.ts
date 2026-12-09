import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { asBlob, settle, tick } from '../../testing/settle';
import { testProviders } from '../../testing/test-providers';
import { AvailabilityPage } from './availability.page';

describe('AvailabilityPage (UC-21)', () => {
  let ctrl: HttpTestingController;
  const availability = {
    date: '2026-12-08',
    durationMinutes: 60,
    spaces: [
      {
        spaceId: 's1',
        spaceName: 'Room A',
        locationId: 'l1',
        timeZone: 'America/Argentina/Buenos_Aires',
        slots: [{ start: '2026-12-08T08:00:00-03:00', end: '2026-12-08T09:00:00-03:00' }],
      },
      {
        spaceId: 's2',
        spaceName: 'Room B',
        locationId: 'l1',
        timeZone: 'America/Argentina/Buenos_Aires',
        slots: [],
      },
    ],
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [AvailabilityPage], providers: testProviders() });
    ctrl = TestBed.inject(HttpTestingController);
  });

  it('shows slots as links to the booking screen, and says when a space has none', async () => {
    const fixture = TestBed.createComponent(AvailabilityPage);
    await settle(fixture, ctrl, { 'GET /availability': availability });
    const el = fixture.nativeElement as HTMLElement;
    const link = el.querySelector('a.slot')!;
    expect(link.textContent).toContain('08:00');
    expect(link.getAttribute('href')).toContain('spaceId=s1');
    expect(link.getAttribute('aria-label')).toContain('reservar Room A');
    expect(el.textContent).toContain('Sin franjas libres');
  });

  it('does not call the API with an out-of-range duration', async () => {
    const fixture = TestBed.createComponent(AvailabilityPage);
    await settle(fixture, ctrl, { 'GET /availability': availability });
    const el = fixture.nativeElement as HTMLElement;
    const input = el.querySelector<HTMLInputElement>('input[type=number]')!;
    input.value = '10';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await tick();
    ctrl.expectNone((r) => r.urlWithParams.includes('/availability'));
    expect(el.textContent).toContain('La duración mínima es de 30 minutos');
  });

  it('filters by the space received in the URL', async () => {
    const fixture = TestBed.createComponent(AvailabilityPage);
    fixture.componentRef.setInput('spaceId', 's1');
    await settle(fixture, ctrl, { 'GET /availability': availability });
    // settle already answered it; run again to read the URL used.
    fixture.componentRef.setInput('spaceId', 's2');
    fixture.detectChanges();
    await tick();
    const req = ctrl.expectOne((r) => r.urlWithParams.includes('/availability'));
    expect(req.request.urlWithParams).toContain('spaceId=s2');
    req.flush(asBlob(availability));
  });

  it('sends exactly one of spaceId or type, as the API requires', async () => {
    const fixture = TestBed.createComponent(AvailabilityPage);
    fixture.detectChanges();
    await tick();
    const first = ctrl.expectOne((r) => r.urlWithParams.includes('/availability'));
    expect(first.request.urlWithParams).toContain('type=MeetingRoom');
    expect(first.request.urlWithParams).not.toContain('spaceId=');
    first.flush(asBlob(availability));
  });
});
