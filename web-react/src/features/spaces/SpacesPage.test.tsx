import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { SpaceType } from '../../api/faro-api.generated';
import { ApiProblem } from '../../core/problem';
import { renderScreen } from '../../test/render';
import { SpacesPage } from './SpacesPage';

const space = (id: string, name: string, type: SpaceType, capacity: number) => ({
  id, name, type, capacity, hourlyRate: 1000, locationId: 'L1',
});

describe('SpacesPage (UC-185)', () => {
  it('lists spaces and asks the API again when a filter changes', async () => {
    const listSpaces = vi.fn(async (_t: string, type: SpaceType | null) => ({
      total: 2,
      items: type ? [space('S2', 'Room B', SpaceType.MeetingRoom, 10)] : [space('S1', 'Room A', SpaceType.MeetingRoom, 6), space('S2', 'Room B', SpaceType.MeetingRoom, 10)],
    }));
    renderScreen(<SpacesPage />, { api: { listSpaces } });
    expect(await screen.findAllByTestId('space-card')).toHaveLength(2);
    expect(screen.getByRole('link', { name: 'Ver disponibilidad de Room A' })).toHaveAttribute('href', '/disponibilidad?spaceId=S1');

    await userEvent.selectOptions(screen.getByLabelText('Tipo'), 'MeetingRoom');
    await userEvent.type(screen.getByLabelText('Capacidad mínima'), '8');
    expect(listSpaces).toHaveBeenLastCalledWith('T1', 'MeetingRoom', 8, false, 1, 100);
    expect(await screen.findAllByTestId('space-card')).toHaveLength(1);
  });

  it('says so when nothing matches', async () => {
    renderScreen(<SpacesPage />, { api: { listSpaces: async () => ({ total: 0, items: [] }) } });
    expect(await screen.findByText('No hay espacios con esos filtros.')).toBeInTheDocument();
  });

  it('shows the API problem with its code (FE-28)', async () => {
    const listSpaces = async () => {
      throw new ApiProblem(403, { title: 'Tenant suspendido', code: 'TenantSuspended', rule: 'BR-02' });
    };
    renderScreen(<SpacesPage />, { api: { listSpaces } });
    expect(await screen.findByRole('alert')).toHaveTextContent('TenantSuspended');
    expect(screen.getByRole('alert')).toHaveTextContent('BR-02');
  });
});
