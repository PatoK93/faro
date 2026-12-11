import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { asBlob, catalogReplies, settle } from '../../testing/settle';
import { base, booking, space, testProviders } from '../../testing/test-providers';
import { NewBookingPage } from './new-booking.page';

describe('NewBookingPage (UC-22)', () => {
  let ctrl: HttpTestingController;

  const create = async (replies: Record<string, unknown> = {}) => {
    const fixture = TestBed.createComponent(NewBookingPage);
    fixture.componentRef.setInput('spaceId', 's1');
    fixture.componentRef.setInput('start', '2026-12-08T10:00:00-03:00');
    fixture.componentRef.setInput('end', '2026-12-08T11:00:00-03:00');
    await settle(fixture, ctrl, {
      ...catalogReplies([space]),
      'GET /spaces/s1': space,
      ...replies,
    });
    return fixture;
  };
  const el = (f: { nativeElement: unknown }) => f.nativeElement as HTMLElement;
  const click = async (
    f: Awaited<ReturnType<typeof create>>,
    text: string,
    replies: Record<string, unknown>,
  ) => {
    const button = Array.from(el(f).querySelectorAll('button')).find((b) =>
      b.textContent?.includes(text),
    )!;
    button.click();
    await settle(f, ctrl, replies);
  };

  const reserve = async (f: Awaited<ReturnType<typeof create>>) => {
    el(f).querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    f.detectChanges();
    ctrl
      .expectOne((r) => r.method === 'POST' && r.url === `${base}/bookings`)
      .flush(asBlob(booking()), { status: 201, statusText: 'Created' });
    await settle(f, ctrl, {});
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [NewBookingPage], providers: testProviders() });
    ctrl = TestBed.inject(HttpTestingController);
  });

  it('asks to pick a slot first when there is none', async () => {
    const fixture = TestBed.createComponent(NewBookingPage);
    await settle(fixture, ctrl, catalogReplies([space]));
    expect(el(fixture).textContent).toContain('Elegí primero una franja');
  });

  it('creates a pending booking with an Idempotency-Key and shows the full price, then confirms it', async () => {
    const f = await create();
    expect(el(f).textContent).toContain('Room A');

    let key: string | null = null;
    el(f).querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    f.detectChanges();
    const req = ctrl.expectOne((r) => r.method === 'POST' && r.url === `${base}/bookings`);
    key = req.request.headers.get('Idempotency-Key');
    expect(key).toMatch(/^[0-9a-f-]{36}$/);
    expect(JSON.parse(req.request.body as string)).toMatchObject({
      spaceId: 's1',
      attendees: 1,
      start: '2026-12-08T10:00:00-03:00',
    });
    req.flush(asBlob(booking()), { status: 201, statusText: 'Created' });
    await settle(f, ctrl, {});

    expect(el(f).querySelector('[data-testid="total"]')?.textContent).toContain('6.050');
    expect(el(f).textContent).toContain('pendiente');

    await click(f, 'Confirmar reserva', {
      'POST /confirm': booking({ paymentStatus: 'AwaitingPayment' }),
      'GET /bookings/b1': booking({
        status: 'Confirmed',
        paymentStatus: 'Paid',
        invoiceNumber: 'A-0001',
      }),
    });
    expect(el(f).textContent).toContain('confirmada');
    expect(el(f).querySelector('[data-testid="invoice"]')?.textContent).toContain('A-0001');
    expect(el(f).textContent).toContain('Ir a Mis reservas');
  });

  it('FE-08: a rejected payment shows the booking cancelled and says why', async () => {
    const f = await create();
    await reserve(f);
    await click(f, 'Confirmar reserva', {
      'POST /confirm': booking({ paymentStatus: 'AwaitingPayment' }),
      'GET /bookings/b1': booking({ status: 'Cancelled', paymentStatus: 'Rejected' }),
    });
    expect(el(f).querySelector('[data-testid="payment-failed"]')?.textContent).toContain(
      'rechazado',
    );
    expect(el(f).textContent).toContain('cancelada');
    expect(el(f).textContent).not.toContain('Confirmar reserva');
  });

  it('FE-08: keeps polling while the payment is processing and then gives up with a notice', async () => {
    const f = await create();
    await reserve(f);
    await click(f, 'Confirmar reserva', {
      'POST /confirm': booking({ paymentStatus: 'AwaitingPayment' }),
      'GET /bookings/b1': booking({ paymentStatus: 'AwaitingPayment' }),
    });
    expect(el(f).querySelector('[data-testid="paying"]')).not.toBeNull();
    expect(el(f).querySelector('[data-testid="still-waiting"]')).not.toBeNull();
  });

  it('shows the API business error with its stable code', async () => {
    const f = await create();
    await click(f, 'Reservar', {
      'POST /bookings': {
        status: 409,
        body: {
          title: 'A business rule was violated',
          detail: 'Space is taken',
          code: 'SpaceNotAvailable',
          rule: 'BR-06',
        },
      },
    });
    const alert = el(f).querySelector('[data-testid="problem-alert"]')!;
    expect(alert.textContent).toContain('SpaceNotAvailable');
    expect(alert.textContent).toContain('BR-06');
  });

  it('blocks submit when attendees is below 1 and sends no request', async () => {
    const f = await create();
    const input = el(f).querySelector<HTMLInputElement>('input[type=number]')!;
    input.value = '0';
    input.dispatchEvent(new Event('input'));
    f.detectChanges();
    el(f).querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await settle(f, ctrl, {});
    expect(el(f).textContent).toContain('al menos 1 asistente');
    ctrl.expectNone((r) => r.method === 'POST');
  });
});
