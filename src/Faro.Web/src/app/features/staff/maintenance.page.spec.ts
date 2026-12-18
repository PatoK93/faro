import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { settle } from '../../testing/settle';
import { fakeAuth, space, testProviders } from '../../testing/test-providers';
import { MaintenancePage } from './maintenance.page';

const marked = {
  id: 'b1',
  spaceId: 's1',
  start: '2026-12-21T13:00:00Z',
  status: 'Confirmed',
  paymentStatus: 'Paid',
  price: { currency: 'ars', total: 1210 },
  needsRelocation: true,
};
const replies = (extra = {}) => ({
  'GET /locations': { items: [], page: 1, pageSize: 100, total: 0 },
  'GET /spaces': { items: [space], page: 1, pageSize: 100, total: 1 },
  'GET /bookings?': { items: [marked], page: 1, pageSize: 100, total: 1 },
  ...extra,
});

describe('MaintenancePage (UC-217, FE-32)', () => {
  it('shows nothing of the tooling to a member', async () => {
    TestBed.configureTestingModule({ imports: [MaintenancePage], providers: testProviders() });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MaintenancePage);
    await settle(fixture, ctrl, replies());
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="staff-only"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="space-row"]')).toBeNull();
  });

  it('puts a space under maintenance, lists the marked booking and relocates it', async () => {
    TestBed.configureTestingModule({
      imports: [MaintenancePage],
      providers: testProviders(fakeAuth({ roles: ['Operator'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MaintenancePage);
    const el = fixture.nativeElement as HTMLElement;
    const button = (text: string) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(text))!;

    await settle(fixture, ctrl, replies());
    expect(el.querySelectorAll('[data-testid="marked-row"]')).toHaveLength(1);

    button('Poner').click();
    await settle(fixture, ctrl, replies({ 'POST /maintenance': { ...space, status: 'UnderMaintenance' } }));
    expect(el.querySelector('[data-testid="notice"]')?.textContent).toContain('en mantenimiento');

    button('Ver opciones').click();
    await settle(
      fixture,
      ctrl,
      replies({ 'GET /relocation-options': [{ ...space, id: 's2', name: 'Room B' }] }),
    );
    button('Mover a Room B').click();
    await settle(
      fixture,
      ctrl,
      replies({
        'POST /relocate': { ...marked, spaceId: 's2', needsRelocation: false },
        'GET /bookings?': { items: [], page: 1, pageSize: 100, total: 0 },
      }),
    );
    expect(el.querySelector('[data-testid="notice"]')?.textContent).toContain('Room B');
    expect(el.querySelector('[data-testid="nothing-to-relocate"]')).not.toBeNull();
  });

  it('with no free space it points to the cancel with reason Maintenance', async () => {
    TestBed.configureTestingModule({
      imports: [MaintenancePage],
      providers: testProviders(fakeAuth({ roles: ['Operator'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MaintenancePage);
    const el = fixture.nativeElement as HTMLElement;
    await settle(fixture, ctrl, replies());
    [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('Ver opciones'))!.click();
    await settle(fixture, ctrl, replies({ 'GET /relocation-options': [] }));
    expect(el.querySelector('[data-testid="no-options"]')?.textContent).toContain('reembolsa todo');
  });

  it('shows the typed error of a relocation that no longer fits (BR-57)', async () => {
    TestBed.configureTestingModule({
      imports: [MaintenancePage],
      providers: testProviders(fakeAuth({ roles: ['Operator'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MaintenancePage);
    const el = fixture.nativeElement as HTMLElement;
    await settle(fixture, ctrl, replies());
    [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('Ver opciones'))!.click();
    await settle(fixture, ctrl, replies({ 'GET /relocation-options': [{ ...space, id: 's2', name: 'Room B' }] }));
    [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('Mover a'))!.click();
    await settle(
      fixture,
      ctrl,
      replies({
        'POST /relocate': {
          status: 409,
          body: { title: 'Space not available', code: 'SpaceNotAvailable', rule: 'BR-06' },
        },
      }),
    );
    expect(el.querySelector('[data-testid="problem-alert"]')?.textContent).toContain('BR-06');
  });
});
