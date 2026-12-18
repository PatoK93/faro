import { BookingStatus, PaymentStatus, type BookingResponse } from '../api/faro-api.generated';
import { formatMoney, formatTime, nextBusinessDay } from './format';
import { waitForPayment } from './payment';

const booking = (p: PaymentStatus) => ({ id: 'B', status: BookingStatus.Pending, paymentStatus: p }) as unknown as BookingResponse;

describe('format', () => {
  it('shows the time in the zone of the location, not the browser one', () => {
    expect(formatTime('2026-12-18T13:00:00Z', 'America/Argentina/Buenos_Aires')).toBe('10:00');
    expect(formatTime('2026-12-18T13:00:00Z', 'UTC')).toBe('13:00');
  });

  it('formats money in es-AR', () => {
    expect(formatMoney(1500, 'ars')).toContain('1.500');
  });

  it('skips weekends', () => {
    expect(nextBusinessDay(new Date(2026, 11, 18))).toBe('2026-12-21'); // Friday → Monday
  });
});

describe('waitForPayment (FE-08)', () => {
  it('asks again until the payment leaves AwaitingPayment', async () => {
    const seq = [PaymentStatus.AwaitingPayment, PaymentStatus.AwaitingPayment, PaymentStatus.Paid];
    const read = vi.fn(async () => booking(seq.shift() ?? PaymentStatus.Paid));
    const done = await waitForPayment(read, 0, 10);
    expect(done.paymentStatus).toBe(PaymentStatus.Paid);
    expect(read).toHaveBeenCalledTimes(3);
  });

  it('gives back the last booking after the tries run out', async () => {
    const read = vi.fn(async () => booking(PaymentStatus.AwaitingPayment));
    const done = await waitForPayment(read, 0, 3);
    expect(done.paymentStatus).toBe(PaymentStatus.AwaitingPayment);
    expect(read).toHaveBeenCalledTimes(4);
  });
});
