import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { BookingStatus, PaymentStatus } from '../../api/faro-api.generated';
import { paymentPolling } from '../../shared/payment';
import { renderScreen, STAFF } from '../../test/render';
import { MyBookingsPage } from './MyBookingsPage';

const price = { currency: 'ars', total: 1210 };
const row = (id: string, status: BookingStatus, paymentStatus: PaymentStatus, extra = {}) => ({
  id, spaceId: 'S1', start: '2026-12-21T13:00:00Z', status, paymentStatus, price, ...extra,
});

beforeEach(() => {
  paymentPolling.delayMs = 0;
});

describe('MyBookingsPage (UC-187)', () => {
  it('lists the member bookings: state, payment and invoice', async () => {
    const listBookingsFeed = vi.fn(async () => ({ total: 1, items: [row('B1', BookingStatus.Confirmed, PaymentStatus.Paid, { invoiceNumber: 'A-0001' })] }));
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    const r = await screen.findByTestId('booking-row');
    expect(r).toHaveTextContent('Room A');
    expect(r).toHaveTextContent('10:00'); // 13:00Z in Buenos Aires
    expect(within(r).getByText('Confirmada')).toBeInTheDocument();
    expect(within(r).getByTestId('invoice')).toHaveTextContent('Factura A-0001');
    expect(listBookingsFeed).toHaveBeenCalledWith('T1', 'M1', undefined, undefined, undefined, undefined, 20, undefined);
    expect(screen.queryByRole('button', { name: /Check-in/ })).toBeNull();
  });

  it('FE-31: a booking marked for relocation explains it, and an unmarked one does not', async () => {
    const listBookingsFeed = vi.fn(async () => ({ total: 2, items: [row('B1', BookingStatus.Confirmed, PaymentStatus.Paid, { needsRelocation: true }), row('B2', BookingStatus.Confirmed, PaymentStatus.Paid)] }));
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    const marks = await screen.findAllByTestId('needs-relocation');
    expect(marks).toHaveLength(1);
    expect(marks[0]).toHaveTextContent('Reubicación pendiente');
  });

  it('filters by state through the API', async () => {
    const listBookingsFeed = vi.fn(async () => ({ total: 0, items: [] }));
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    await screen.findByText('No tenés reservas con esos filtros.');
    await userEvent.selectOptions(screen.getByLabelText('Estado'), 'Cancelled');
    expect(listBookingsFeed).toHaveBeenLastCalledWith('T1', 'M1', 'Cancelled', undefined, undefined, undefined, 20, undefined);
  });

  it('shows the refund before cancelling, asks for a reason, then cancels', async () => {
    const items = [row('B1', BookingStatus.Confirmed, PaymentStatus.Paid)];
    const api = {
      listBookingsFeed: async () => ({ total: 1, items }),
      previewRefund: async () => ({ amount: 605, rate: 0.5, explanation: 'Falta menos de 24 horas.' }),
      cancelBooking: vi.fn(async () => row('B1', BookingStatus.Cancelled, PaymentStatus.Refunding, { refund: { amount: 605 } })),
    };
    renderScreen(<MyBookingsPage />, { api });
    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar Room A' }));
    expect(await screen.findByTestId('refund-notice')).toHaveTextContent('50%');

    await userEvent.click(screen.getByRole('button', { name: 'Confirmar cancelación' }));
    expect(screen.getByText('Contanos el motivo de la cancelación')).toBeInTheDocument();
    expect(api.cancelBooking).not.toHaveBeenCalled();

    await userEvent.type(screen.getByLabelText('Motivo'), 'Cambio de planes');
    await userEvent.click(screen.getByRole('button', { name: 'Confirmar cancelación' }));
    expect(await screen.findByTestId('notice')).toHaveTextContent('Reserva cancelada. Reembolso: 605 ARS.');
    expect(api.cancelBooking).toHaveBeenCalledWith('T1', 'B1', { reason: 'Cambio de planes', operatorReason: undefined });
  });

  it('staff see the whole tenant and can check in (FE-13)', async () => {
    const api = {
      listBookingsFeed: vi.fn(async () => ({ total: 1, items: [row('B1', BookingStatus.Confirmed, PaymentStatus.Paid)] })),
      checkInBooking: vi.fn(async () => row('B1', BookingStatus.CheckedIn, PaymentStatus.Paid)),
    };
    renderScreen(<MyBookingsPage />, { api, token: STAFF });
    expect(await screen.findByRole('heading', { name: 'Reservas del tenant' })).toBeInTheDocument();
    expect(api.listBookingsFeed).toHaveBeenCalledWith('T1', undefined, undefined, undefined, undefined, undefined, 20, undefined);
    await userEvent.click(screen.getByRole('button', { name: 'Check-in Room A' }));
    expect(await screen.findByTestId('notice')).toHaveTextContent('Check-in registrado.');
  });

  it('confirming a pending booking waits for the payment', async () => {
    const api = {
      listBookingsFeed: async () => ({ total: 1, items: [row('B1', BookingStatus.Pending, PaymentStatus.None)] }),
      confirmBooking: async () => row('B1', BookingStatus.Pending, PaymentStatus.AwaitingPayment),
      getBooking: async () => row('B1', BookingStatus.Confirmed, PaymentStatus.Paid),
    };
    renderScreen(<MyBookingsPage />, { api });
    await userEvent.click(await screen.findByRole('button', { name: 'Confirmar Room A' }));
    expect(await screen.findByTestId('notice')).toHaveTextContent('Reserva confirmada.');
  });
});

describe('MyBookingsPage: a changed filter never leaves old rows on screen', () => {
  it('shows the loading state, not the rows of the previous filter, while the new answer is on its way', async () => {
    let release: (v: { total: number; items: ReturnType<typeof row>[] }) => void = () => undefined;
    const listBookingsFeed = vi
      .fn()
      .mockResolvedValueOnce({ total: 1, items: [row('B1', BookingStatus.Pending, PaymentStatus.None)] })
      .mockImplementationOnce(() => new Promise((r) => (release = r)));
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    expect(await screen.findByTestId('booking-row')).toHaveTextContent('Pendiente');
    await userEvent.selectOptions(screen.getByLabelText('Estado'), 'Cancelled');
    expect(screen.queryByTestId('booking-row')).toBeNull();
    expect(screen.getByRole('status')).toHaveTextContent('Cargando reservas…');
    release({ total: 1, items: [row('B2', BookingStatus.Cancelled, PaymentStatus.None)] });
    expect(await screen.findByTestId('booking-row')).toHaveTextContent('Cancelada');
  });
});

describe('MyBookingsPage: load more (FE-34)', () => {
  it('shows Cargar más only while there is a next slice, appends it and keeps what was shown', async () => {
    const listBookingsFeed = vi
      .fn()
      .mockResolvedValueOnce({ items: [row('B1', BookingStatus.Pending, PaymentStatus.None)], nextCursor: 'c1' })
      .mockResolvedValueOnce({ items: [row('B2', BookingStatus.Confirmed, PaymentStatus.Paid)], nextCursor: undefined });
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    expect(await screen.findAllByTestId('booking-row')).toHaveLength(1);

    await userEvent.click(await screen.findByTestId('load-more')); // the button shows one render after the rows (state set in an effect) / el botón aparece un render después de las filas

    expect(await screen.findAllByTestId('booking-row')).toHaveLength(2);
    expect(listBookingsFeed).toHaveBeenLastCalledWith('T1', 'M1', undefined, undefined, undefined, 'c1', 20, undefined);
    expect(screen.queryByTestId('load-more')).toBeNull();
  });

  it('starts over when a filter changes', async () => {
    const listBookingsFeed = vi
      .fn()
      .mockResolvedValueOnce({ items: [row('B1', BookingStatus.Pending, PaymentStatus.None)], nextCursor: 'c1' })
      .mockResolvedValueOnce({ items: [row('B2', BookingStatus.Confirmed, PaymentStatus.Paid)], nextCursor: undefined })
      .mockResolvedValueOnce({ items: [row('B3', BookingStatus.Cancelled, PaymentStatus.None)], nextCursor: undefined });
    renderScreen(<MyBookingsPage />, { api: { listBookingsFeed } });
    await screen.findAllByTestId('booking-row');
    await userEvent.click(await screen.findByTestId('load-more')); // the button shows one render after the rows (state set in an effect) / el botón aparece un render después de las filas
    expect(await screen.findAllByTestId('booking-row')).toHaveLength(2);

    await userEvent.selectOptions(screen.getByLabelText('Estado'), 'Cancelled');

    const rows = await screen.findAllByTestId('booking-row');
    expect(rows).toHaveLength(1);
    expect(rows[0]).toHaveTextContent('Cancelada');
    expect(listBookingsFeed).toHaveBeenLastCalledWith('T1', 'M1', 'Cancelled', undefined, undefined, undefined, 20, undefined);
  });
});
