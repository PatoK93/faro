import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { BookingStatus, PaymentStatus, SpaceStatus } from '../../api/faro-api.generated';
import { renderScreen, STAFF } from '../../test/render';
import { MaintenancePage } from './MaintenancePage';
import { MonthlyFeesPage } from './MonthlyFeesPage';

const space = (id: string, name: string, status = SpaceStatus.Active) => ({ id, name, status, locationId: 'l1', capacity: 4, hourlyRate: 1000, attributes: '' });
const marked = { id: 'B1', spaceId: 'S1', start: '2026-12-21T13:00:00Z', status: BookingStatus.Confirmed, paymentStatus: PaymentStatus.Paid, price: { currency: 'ars', total: 1210 }, needsRelocation: true };

describe('MaintenancePage (UC-217, FE-32)', () => {
  it('is for staff only', async () => {
    renderScreen(<MaintenancePage />, { api: {} });
    expect(await screen.findByTestId('staff-only')).toBeInTheDocument();
  });

  it('starts maintenance, lists the marked booking and relocates it', async () => {
    const api = {
      listSpaces: vi.fn(async () => ({ total: 1, items: [space('S1', 'Room A')] })),
      listBookings: vi.fn(async () => ({ total: 1, items: [marked] })),
      startSpaceMaintenance: vi.fn(async () => space('S1', 'Room A', SpaceStatus.UnderMaintenance)),
      relocationOptions: vi.fn(async () => [space('S2', 'Room B')]),
      relocateBooking: vi.fn(async () => ({ ...marked, spaceId: 'S2', needsRelocation: false })),
    };
    renderScreen(<MaintenancePage />, { api, token: STAFF });
    expect(await screen.findAllByTestId('marked-row')).toHaveLength(1);
    expect(api.listBookings).toHaveBeenCalledWith('T1', undefined, undefined, undefined, undefined, 1, 100, true);

    await userEvent.click(await screen.findByRole('button', { name: 'Poner Room A en mantenimiento' }));
    expect(await screen.findByTestId('notice')).toHaveTextContent('en mantenimiento');
    expect(api.startSpaceMaintenance).toHaveBeenCalledWith('T1', 'S1');

    await userEvent.click(screen.getByRole('button', { name: 'Ver opciones de Room A' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Mover a Room B' }));
    expect(api.relocateBooking).toHaveBeenCalledWith('T1', 'B1', { spaceId: 'S2' });
    expect(await screen.findByTestId('notice')).toHaveTextContent('Reserva movida a Room B');
  });

  it('with no free space it points to the cancel with reason Maintenance', async () => {
    const api = {
      listSpaces: async () => ({ total: 0, items: [] }),
      listBookings: async () => ({ total: 1, items: [marked] }),
      relocationOptions: async () => [],
    };
    renderScreen(<MaintenancePage />, { api, token: STAFF });
    await userEvent.click(await screen.findByRole('button', { name: 'Ver opciones de Room A' }));
    expect(await screen.findByTestId('no-options')).toHaveTextContent('se reembolsa todo');
  });

  it('shows the typed error of a relocation that no longer fits (BR-57)', async () => {
    const api = {
      listSpaces: async () => ({ total: 0, items: [] }),
      listBookings: async () => ({ total: 1, items: [marked] }),
      relocationOptions: async () => [space('S2', 'Room B')],
      relocateBooking: async () => {
        throw Object.assign(new Error('x'), { status: 409, response: JSON.stringify({ title: 'Space not available', code: 'SpaceNotAvailable', rule: 'BR-06' }) });
      },
    };
    renderScreen(<MaintenancePage />, { api, token: STAFF });
    await userEvent.click(await screen.findByRole('button', { name: 'Ver opciones de Room A' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Mover a Room B' }));
    expect(await screen.findByTestId('problem-alert')).toBeInTheDocument();
  });
});

const fee = (id: string, status: string, extra = {}) => ({ id, memberId: `m-${id}`, period: '2026-12', status, net: 2000, vat: 420, total: 2420, currency: 'Ars', createdAt: '2026-12-01T00:00:00Z', ...extra });

describe('MonthlyFeesPage (UC-215, UC-216, FE-33)', () => {
  it('is for staff only', async () => {
    renderScreen(<MonthlyFeesPage />, { api: {} });
    expect(await screen.findByTestId('staff-only')).toBeInTheDocument();
  });

  it('lists the fees and charges only a rejected one again', async () => {
    const api = {
      listMonthlyInvoices: vi.fn(async () => [fee('a', 'Paid', { number: 'A-0000001' }), fee('b', 'Voided', { voidReason: 'Declined' })]),
      retryMonthlyInvoice: vi.fn(async () => undefined),
    };
    renderScreen(<MonthlyFeesPage />, { api, token: STAFF });
    const rows = await screen.findAllByTestId('fee-row');
    expect(rows).toHaveLength(2);
    expect(within(rows[0]!).getByTestId('invoice')).toHaveTextContent('A-0000001');
    expect(within(rows[1]!).getByTestId('void-reason')).toHaveTextContent('Declined');
    expect(screen.getAllByRole('button', { name: /Cobrar de nuevo/ })).toHaveLength(1);

    await userEvent.click(screen.getByRole('button', { name: 'Cobrar de nuevo a m-b' }));
    expect(api.retryMonthlyInvoice).toHaveBeenCalledWith('T1', 'b');
    expect(await screen.findByTestId('notice')).toHaveTextContent('Nuevo cobro');
  });

  it('shows an empty period', async () => {
    renderScreen(<MonthlyFeesPage />, { api: { listMonthlyInvoices: async () => [] }, token: STAFF });
    expect(await screen.findByTestId('no-fees')).toBeInTheDocument();
  });
});
