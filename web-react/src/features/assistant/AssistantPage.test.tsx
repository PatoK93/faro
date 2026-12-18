import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiProblem } from '../../core/problem';
import { renderScreen } from '../../test/render';
import { AssistantPage, explain } from './AssistantPage';

const proposal = { spaceId: 'S1', spaceName: 'Room A', start: '2026-12-21T18:00:00Z', end: '2026-12-21T19:00:00Z', timeZone: 'America/Argentina/Buenos_Aires', attendees: 4, adjusted: true };

describe('AssistantPage (UC-188, FE-23 to FE-26)', () => {
  it('answers with its sources', async () => {
    const askAssistant = vi.fn(async () => ({ answer: 'Hasta 24 h antes.', grounded: true, citations: [{ source: 'cancelaciones.md', snippet: '24 horas' }] }));
    renderScreen(<AssistantPage />, { api: { askAssistant } });
    await userEvent.type(screen.getByLabelText('Tu pregunta'), '¿Cuándo puedo cancelar?');
    await userEvent.click(screen.getByRole('button', { name: 'Preguntar' }));
    expect(await screen.findByTestId('answer')).toHaveTextContent('Hasta 24 h antes.');
    expect(screen.getByTestId('citation')).toHaveTextContent('cancelaciones.md');
    expect(askAssistant).toHaveBeenCalledWith('T1', { question: '¿Cuándo puedo cancelar?' });
    expect(screen.queryByTestId('no-evidence')).toBeNull();
  });

  it('says so instead of inventing when there is no evidence', async () => {
    renderScreen(<AssistantPage />, { api: { askAssistant: async () => ({ answer: 'No sé.', grounded: false, citations: [] }) } });
    await userEvent.type(screen.getByLabelText('Tu pregunta'), 'algo raro');
    await userEvent.click(screen.getByRole('button', { name: 'Preguntar' }));
    expect(await screen.findByTestId('no-evidence')).toBeInTheDocument();
  });

  it('validates the text before calling the API', async () => {
    const askAssistant = vi.fn();
    renderScreen(<AssistantPage />, { api: { askAssistant } });
    await userEvent.click(screen.getByRole('button', { name: 'Preguntar' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Escribí una pregunta');
    expect(askAssistant).not.toHaveBeenCalled();
  });

  it('agent mode: the proposal waits, Approve books what is shown and the result gets the focus', async () => {
    const api = {
      startAssistantAgent: async () => ({ threadId: 'th1', status: 'awaitingApproval', answer: 'Te propongo esto.', proposal, booking: undefined, citations: [] }),
      decideAssistantAgent: vi.fn(async () => ({ threadId: 'th1', status: 'done', answer: 'Reserva creada.', proposal: undefined, booking: { bookingId: 'B1', status: 'Pending', start: proposal.start, end: proposal.end }, citations: [] })),
    };
    renderScreen(<AssistantPage />, { api });
    await userEvent.click(screen.getByLabelText('Reservar un espacio (con tu aprobación)'));
    await userEvent.type(screen.getByLabelText('Tu pedido de reserva'), 'una sala para 4 mañana a las 15');
    await userEvent.click(screen.getByRole('button', { name: 'Pedir reserva' }));
    expect(await screen.findByTestId('proposal-space')).toHaveTextContent('Room A');
    expect(screen.getByTestId('proposal-when')).toHaveTextContent('15:00');
    expect(screen.getByTestId('proposal-adjusted')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Aprobar' }));
    expect(api.decideAssistantAgent).toHaveBeenCalledWith('T1', 'th1', { approve: true });
    expect(await screen.findByText('Reserva creada.')).toHaveFocus();
    expect(screen.queryByTestId('proposal')).toBeNull();
  });

  it('an expired proposal books nothing and says so (404 on decide)', async () => {
    const api = {
      startAssistantAgent: async () => ({ threadId: 'th1', status: 'awaitingApproval', answer: 'ok', proposal, booking: undefined, citations: [] }),
      decideAssistantAgent: async () => {
        throw new ApiProblem(404, { title: 'No encontrado' });
      },
    };
    renderScreen(<AssistantPage />, { api });
    await userEvent.click(screen.getByLabelText('Reservar un espacio (con tu aprobación)'));
    await userEvent.type(screen.getByLabelText('Tu pedido de reserva'), 'una sala');
    await userEvent.click(screen.getByRole('button', { name: 'Pedir reserva' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Rechazar' }));
    expect(await screen.findByTestId('assistant-error')).toHaveTextContent('No se creó nada');
  });

  it('explains each failure in plain language', () => {
    expect(explain(new ApiProblem(503, {}), 'ask')).toContain('no está disponible');
    expect(explain(new ApiProblem(429, {}), 'agent')).toContain('tope de uso');
    expect(explain(new ApiProblem(0, {}), 'ask')).toContain('conexión');
  });
});
