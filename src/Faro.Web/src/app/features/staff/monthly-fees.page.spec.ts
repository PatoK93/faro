import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { settle } from '../../testing/settle';
import { fakeAuth, testProviders } from '../../testing/test-providers';
import { MonthlyFeesPage } from './monthly-fees.page';

const fee = (id: string, status: string, extra = {}) => ({
  id,
  memberId: 'm-' + id,
  period: '2026-12',
  status,
  net: 2000,
  vat: 420,
  total: 2420,
  currency: 'Ars',
  createdAt: '2026-12-01T00:00:00Z',
  ...extra,
});

describe('MonthlyFeesPage (UC-215, UC-216, FE-33)', () => {
  it('is for staff only', async () => {
    TestBed.configureTestingModule({ imports: [MonthlyFeesPage], providers: testProviders() });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MonthlyFeesPage);
    await settle(fixture, ctrl, {});
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="staff-only"]')).not.toBeNull();
  });

  it('lists the fees with number and reason, and charges a rejected one again', async () => {
    TestBed.configureTestingModule({
      imports: [MonthlyFeesPage],
      providers: testProviders(fakeAuth({ roles: ['TenantAdmin'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MonthlyFeesPage);
    const el = fixture.nativeElement as HTMLElement;
    const list = {
      'GET /monthly-invoices': [
        fee('a', 'Paid', { number: 'A-0000001' }),
        fee('b', 'Voided', { voidReason: 'Declined' }),
      ],
    };
    await settle(fixture, ctrl, list);
    expect(el.querySelectorAll('[data-testid="fee-row"]')).toHaveLength(2);
    expect(el.querySelector('[data-testid="invoice"]')?.textContent).toContain('A-0000001');
    expect(el.querySelector('[data-testid="void-reason"]')?.textContent).toContain('Declined');
    const retries = [...el.querySelectorAll('button')].filter((b) => b.textContent?.includes('Cobrar de nuevo'));
    expect(retries).toHaveLength(1); // only the rejected fee / solo la rechazada

    retries[0].click();
    await settle(fixture, ctrl, { ...list, 'POST /retry': {} });
    expect(el.querySelector('[data-testid="notice"]')?.textContent).toContain('Nuevo cobro');
  });

  it('shows an empty period', async () => {
    TestBed.configureTestingModule({
      imports: [MonthlyFeesPage],
      providers: testProviders(fakeAuth({ roles: ['Operator'], member: null })),
    });
    const ctrl = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(MonthlyFeesPage);
    await settle(fixture, ctrl, { 'GET /monthly-invoices': [] });
    expect((fixture.nativeElement as HTMLElement).querySelector('[data-testid="no-fees"]')).not.toBeNull();
  });
});
