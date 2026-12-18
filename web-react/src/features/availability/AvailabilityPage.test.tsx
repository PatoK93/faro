import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderScreen } from '../../test/render';
import { AvailabilityPage } from './AvailabilityPage';

const response = {
  date: '2026-12-21', durationMinutes: 60,
  spaces: [{ spaceId: 'S1', spaceName: 'Room A', timeZone: 'America/Argentina/Buenos_Aires', slots: [{ start: '2026-12-21T11:00:00Z', end: '2026-12-21T12:00:00Z' }] }],
};

describe('AvailabilityPage (UC-185)', () => {
  it('shows slots in the time zone of the location, linked to the booking screen', async () => {
    const availability = vi.fn(async () => response);
    renderScreen(<AvailabilityPage />, { api: { availability } });
    const slot = await screen.findByRole('link', { name: '08:00 a 09:00, reservar Room A' });
    expect(slot).toHaveAttribute('href', expect.stringContaining('/reservar?spaceId=S1'));
    expect(screen.getByRole('region', { name: 'Franjas de Room A' })).toBeInTheDocument();
  });

  it('validates the duration and does not call the API with a bad one', async () => {
    const availability = vi.fn(async () => response);
    renderScreen(<AvailabilityPage />, { api: { availability } });
    await screen.findByTestId('space-slots');
    availability.mockClear();
    const input = screen.getByLabelText('Duración (minutos)');
    await userEvent.clear(input);
    await userEvent.type(input, '10');
    expect(screen.getByText('La duración mínima es de 30 minutos')).toBeInTheDocument();
    expect(availability).not.toHaveBeenCalled();
  });

  it('asks for one space only when the address names it (spaceId xor type)', async () => {
    const availability = vi.fn(async () => response);
    renderScreen(<AvailabilityPage />, { api: { availability }, route: '/?spaceId=S1' });
    await screen.findByTestId('space-slots');
    expect(availability).toHaveBeenCalledWith('T1', expect.any(String), 'S1', null, 60);
    expect(screen.getByLabelText('Tipo')).toBeDisabled();
  });
});
