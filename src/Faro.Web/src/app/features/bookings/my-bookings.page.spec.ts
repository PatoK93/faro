import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { asBlob, catalogReplies, settle, tick } from '../../testing/settle';
import { booking, fakeAuth, space, testProviders } from '../../testing/test-providers';
import { MyBookingsPage } from './my-bookings.page';

describe('MyBookingsPage (UC-23)', () => {
  let ctrl: HttpTestingController;
  const list = (items: object[]) => ({
    'GET /bookings/feed?': { items, page: 1, pageSize: 100, total: items.length },
  });
  const refund = { rate: 0.5, amount: 3025, rule: 'BR-30', explanation: 'Partial refund tier.' };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [MyBookingsPage], providers: testProviders() });
    ctrl = TestBed.inject(HttpTestingController);
  });

  const open = async (items: object[], extra: Record<string, unknown> = {}) => {
    const fixture = TestBed.createComponent(MyBookingsPage);
    await settle(fixture, ctrl, { ...catalogReplies([space]), ...list(items), ...extra });
    return fixture;
  };
  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;
  const button = (f: { nativeElement: unknown }, text: string) =>
    Array.from(el(f).querySelectorAll('button')).find((b) => b.textContent?.includes(text))!;

  it('lists my bookings in the time zone of the location, with status and total', async () => {
    const f = await open([booking()]);
    const row = el(f).querySelector('[data-testid="booking-row"]')!;
    expect(row.textContent).toContain('Room A');
    expect(row.textContent).toContain('08/12/2026');
    expect(row.textContent).toContain('10:00');
    expect(row.textContent).toContain('Pendiente');
    expect(row.textContent).toContain('6.050');
  });

  it('filters only my bookings and by status', async () => {
    const f = await open([booking()]);
    const select = el(f).querySelector('select') as HTMLSelectElement;
    select.value = 'Confirmed';
    select.dispatchEvent(new Event('input'));
    f.detectChanges();
    await tick();
    const req = ctrl.expectOne(
      (r) => r.urlWithParams.includes('/bookings/feed?') && r.urlWithParams.includes('status=Confirmed'),
    );
    expect(req.request.urlWithParams).toContain('memberId=');
    req.flush(asBlob({ items: [], page: 1, pageSize: 100, total: 0 }));
    await settle(f, ctrl, {});
    expect(el(f).textContent).toContain('No tenés reservas');
  });

  it('shows the refund notice before cancelling and cancels with a reason', async () => {
    const f = await open([booking({ status: 'Confirmed' })], { 'GET /refund-preview': refund });
    button(f, 'Cancelar Room A').click();
    await settle(f, ctrl, { 'GET /refund-preview': refund });
    expect(el(f).querySelector('[data-testid="refund-notice"]')?.textContent).toContain('3.025');

    // Without a reason it must not call the API. / Sin motivo no debe llamar a la API.
    button(f, 'Confirmar cancelación').click();
    await settle(f, ctrl, {});
    expect(el(f).textContent).toContain('Contanos el motivo');

    const reason = el(f).querySelector<HTMLInputElement>('input[type=text]')!;
    reason.value = 'Cambio de planes';
    reason.dispatchEvent(new Event('input'));
    f.detectChanges();
    button(f, 'Confirmar cancelación').click();
    await settle(f, ctrl, {
      'POST /cancel': booking({ status: 'Cancelled', refund }),
      'GET /bookings/feed?': {
        items: [booking({ status: 'Cancelled', refund })],
        page: 1,
        pageSize: 100,
        total: 1,
      },
    });
    expect(el(f).querySelector('[data-testid="notice"]')?.textContent).toContain(
      'Reserva cancelada',
    );
    expect(el(f).querySelector('[data-testid="booking-row"]')?.textContent).toContain('Cancelada');
  });

  it('confirms a pending booking', async () => {
    const f = await open([booking()]);
    button(f, 'Confirmar Room A').click();
    await settle(f, ctrl, {
      'POST /confirm': booking({ paymentStatus: 'AwaitingPayment' }),
      'GET /bookings/b1': booking({ status: 'Confirmed', paymentStatus: 'Paid' }),
      'GET /bookings/feed?': {
        items: [booking({ status: 'Confirmed', paymentStatus: 'Paid', invoiceNumber: 'A-0001' })],
        page: 1,
        pageSize: 100,
        total: 1,
      },
    });
    expect(el(f).querySelector('[data-testid="notice"]')?.textContent).toContain(
      'Reserva confirmada',
    );
  });

  it('FE-34: shows Cargar más only with a next slice, appends it and keeps what was shown', async () => {
    const f = await open([booking()], {
      'GET /bookings/feed?': { items: [booking()], nextCursor: 'c1' },
    });
    expect(el(f).querySelectorAll('[data-testid="booking-row"]').length).toBe(1);

    el(f).querySelector<HTMLButtonElement>('[data-testid="load-more"]')!.click();
    await settle(f, ctrl, {
      'GET cursor=c1': { items: [booking({ id: 'b2', status: 'Confirmed' })] },
    });

    expect(el(f).querySelectorAll('[data-testid="booking-row"]').length).toBe(2);
    expect(el(f).querySelector('[data-testid="load-more"]')).toBeNull();
  });

  it('FE-34: a changed filter starts over from the first slice', async () => {
    const f = await open([booking()], {
      'GET /bookings/feed?': { items: [booking()], nextCursor: 'c1' },
    });
    el(f).querySelector<HTMLButtonElement>('[data-testid="load-more"]')!.click();
    await settle(f, ctrl, { 'GET cursor=c1': { items: [booking({ id: 'b2' })] } });
    expect(el(f).querySelectorAll('[data-testid="booking-row"]').length).toBe(2);

    const select = el(f).querySelector('select') as HTMLSelectElement;
    select.value = 'Cancelled';
    select.dispatchEvent(new Event('input'));
    f.detectChanges();
    await settle(f, ctrl, {
      'GET status=Cancelled': { items: [booking({ id: 'b3', status: 'Cancelled' })] },
    });

    expect(el(f).querySelectorAll('[data-testid="booking-row"]').length).toBe(1);
    expect(el(f).querySelector('[data-testid="load-more"]')).toBeNull();
  });

  it('FE-31: a booking marked for relocation explains it, and an unmarked one does not', async () => {
    const f = await open([booking({ status: 'Confirmed', needsRelocation: true }), booking({ id: 'b2' })]);
    const marks = el(f).querySelectorAll('[data-testid="needs-relocation"]');
    expect(marks.length).toBe(1);
    expect(marks[0].textContent).toContain('Reubicación pendiente');
  });

  it('FE-09: shows the payment state and the invoice number next to the booking', async () => {
    const f = await open([
      booking({ status: 'Confirmed', paymentStatus: 'Paid', invoiceNumber: 'A-0001' }),
    ]);
    const row = el(f).querySelector('[data-testid="booking-row"]')!;
    expect(row.textContent).toContain('Pagada');
    expect(row.querySelector('[data-testid="invoice"]')?.textContent).toContain('A-0001');
  });

  it('FE-09: a booking whose payment was rejected says so and offers no confirm button', async () => {
    const f = await open([booking({ status: 'Cancelled', paymentStatus: 'Rejected' })]);
    const row = el(f).querySelector('[data-testid="booking-row"]')!;
    expect(row.textContent).toContain('Pago rechazado');
    expect(row.textContent).not.toContain('Confirmar Room A');
  });

  describe('FE-13: staff actions follow the role', () => {
    const asStaff = () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        imports: [MyBookingsPage],
        providers: testProviders(fakeAuth({ roles: ['Operator'], member: null })),
      });
      ctrl = TestBed.inject(HttpTestingController);
    };

    it('a Member sees no check-in and no operator reason', async () => {
      const f = await open([booking({ status: 'Confirmed', paymentStatus: 'Paid' })], {
        'GET /refund-preview': refund,
      });
      expect(button(f, 'Check-in')).toBeUndefined();
      expect(el(f).querySelector('h1')?.textContent).toBe('Mis reservas');
      button(f, 'Cancelar Room A').click();
      await settle(f, ctrl, { 'GET /refund-preview': refund });
      expect(el(f).textContent).not.toContain('Motivo del operador');
    });

    it('an Operator lists the tenant, can check in, and cancels with an operator reason', async () => {
      asStaff();
      const f = await open([booking({ status: 'Confirmed', paymentStatus: 'Paid' })], {
        'GET /refund-preview': refund,
      });
      expect(el(f).querySelector('h1')?.textContent).toBe('Reservas del tenant');
      expect(button(f, 'Check-in Room A')).toBeDefined();

      button(f, 'Cancelar Room A').click();
      await settle(f, ctrl, { 'GET /refund-preview': refund });
      expect(el(f).textContent).toContain('Motivo del operador');
      const reason = el(f).querySelector('input[type="text"]') as HTMLInputElement;
      reason.value = 'Obra en el piso';
      reason.dispatchEvent(new Event('input'));
      f.detectChanges();
      button(f, 'Confirmar cancelación').click();
      await tick();
      const req = ctrl.expectOne((r) => r.method === 'POST' && r.url.endsWith('/cancel'));
      expect(JSON.parse(req.request.body as string)).toMatchObject({
        reason: 'Obra en el piso',
        operatorReason: 'Maintenance',
      });
      req.flush(asBlob(booking({ status: 'Cancelled', refund })));
      await settle(f, ctrl, list([]));
    });
  });
});
