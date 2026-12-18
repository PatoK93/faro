import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { BookingStatus, PaymentStatus } from '../../api/faro-api.generated';
import { ApiProblem } from '../../core/problem';
import { paymentPolling } from '../../shared/payment';
import { renderScreen, STAFF } from '../../test/render';
import { NewBookingPage } from './NewBookingPage';

const route = '/?spaceId=S1&start=2026-12-21T13:00:00Z&end=2026-12-21T14:00:00Z';
const space = { id: 'S1', name: 'Room A', capacity: 6, hourlyRate: 1000 };
const price = { currency: 'ars', lines: [{ description: 'Tarifa por hora', amount: 1000 }], netAmount: 1000, vatAmount: 210, total: 1210 };
const booking = (status: BookingStatus, paymentStatus: PaymentStatus, extra = {}) => ({ id: 'B1', spaceId: 'S1', status, paymentStatus, price, ...extra });

beforeEach(() => {
  paymentPolling.delayMs = 0;
  paymentPolling.maxTries = 3;
});

describe('NewBookingPage (UC-186)', () => {
  it('asks for a slot first when the address has none', () => {
    renderScreen(<NewBookingPage />, { api: {} });
    expect(screen.getByRole('link', { name: 'Disponibilidad' })).toBeInTheDocument();
  });

  it('a staff account cannot book for itself (FE-13)', () => {
    renderScreen(<NewBookingPage />, { api: {}, token: STAFF, route });
    expect(screen.getByTestId('needs-member')).toBeInTheDocument();
  });

  it('reserve → price with VAT → confirm → waits for the payment → invoice', async () => {
    const api = {
      getSpace: async () => space,
      createBooking: vi.fn(async () => booking(BookingStatus.Pending, PaymentStatus.None)),
      confirmBooking: vi.fn(async () => booking(BookingStatus.Pending, PaymentStatus.AwaitingPayment)),
      getBooking: vi.fn()
        .mockResolvedValueOnce(booking(BookingStatus.Pending, PaymentStatus.AwaitingPayment))
        .mockResolvedValue(booking(BookingStatus.Confirmed, PaymentStatus.Paid, { invoiceNumber: 'A-0001' })),
    };
    renderScreen(<NewBookingPage />, { api, route });
    await userEvent.click(screen.getByRole('button', { name: 'Reservar' }));
    const card = await screen.findByRole('region', { name: 'Precio de la reserva' });
    expect(card).toHaveTextContent('Reserva pendiente');
    expect(screen.getByTestId('total')).toHaveTextContent('1.210');
    expect(api.createBooking).toHaveBeenCalledWith('T1', expect.any(String), expect.objectContaining({ memberId: 'M1', spaceId: 'S1', attendees: 1 }));

    await userEvent.click(screen.getByRole('button', { name: 'Confirmar reserva' }));
    expect(await screen.findByRole('heading', { name: 'Reserva confirmada' })).toBeInTheDocument();
    expect(screen.getByTestId('invoice')).toHaveTextContent('Factura A-0001');
    expect(screen.getByRole('link', { name: 'Ir a Mis reservas' })).toBeInTheDocument();
  });

  it('tells a rejected payment and never charges (FE-08)', async () => {
    const api = {
      getSpace: async () => space,
      createBooking: async () => booking(BookingStatus.Pending, PaymentStatus.None),
      confirmBooking: async () => booking(BookingStatus.Pending, PaymentStatus.AwaitingPayment),
      getBooking: async () => booking(BookingStatus.Cancelled, PaymentStatus.Rejected),
    };
    renderScreen(<NewBookingPage />, { api, route });
    await userEvent.click(screen.getByRole('button', { name: 'Reservar' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Confirmar reserva' }));
    expect(await screen.findByTestId('payment-failed')).toHaveTextContent('rechazado');
  });

  it('stops waiting and sends the member to My bookings when the payment drags on', async () => {
    const api = {
      getSpace: async () => space,
      createBooking: async () => booking(BookingStatus.Pending, PaymentStatus.None),
      confirmBooking: async () => booking(BookingStatus.Pending, PaymentStatus.AwaitingPayment),
      getBooking: async () => booking(BookingStatus.Pending, PaymentStatus.AwaitingPayment),
    };
    renderScreen(<NewBookingPage />, { api, route });
    await userEvent.click(screen.getByRole('button', { name: 'Reservar' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Confirmar reserva' }));
    expect(await screen.findByTestId('still-waiting')).toBeInTheDocument();
  });

  it('validates attendees and shows the rule that blocked the booking (FE-28)', async () => {
    const createBooking = vi.fn(async () => {
      throw new ApiProblem(409, { title: 'Espacio ocupado', code: 'SpaceNotAvailable', rule: 'BR-05' });
    });
    renderScreen(<NewBookingPage />, { api: { getSpace: async () => space, createBooking }, route });
    const attendees = screen.getByLabelText('Asistentes');
    await userEvent.clear(attendees);
    await userEvent.type(attendees, '0');
    expect(screen.getByText('Tiene que haber al menos 1 asistente')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Reservar' }));
    expect(createBooking).not.toHaveBeenCalled();

    await userEvent.clear(attendees);
    await userEvent.type(attendees, '3');
    await userEvent.click(screen.getByRole('button', { name: 'Reservar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('SpaceNotAvailable');
  });
});
