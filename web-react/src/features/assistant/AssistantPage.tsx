import { useEffect, useRef, useState, type FormEvent } from 'react';
import type {
  AgentBookingResponse,
  AgentProposalResponse,
  CitationResponse,
} from '../../api/faro-api.generated';
import { useApi } from '../../core/api-context';
import { useAuth } from '../../core/auth';
import { ApiProblem } from '../../core/problem';

type Mode = 'ask' | 'agent';

interface Turn {
  id: number;
  mode: Mode;
  question: string;
  pending: boolean;
  answer?: string;
  grounded?: boolean;
  citations: CitationResponse[];
  error?: string;
  // Agent mode (FE-25): the proposal waits for a person; until they decide nothing is booked. / Modo agente: la propuesta espera a una persona.
  threadId?: string;
  proposal?: AgentProposalResponse;
  deciding?: boolean;
  booking?: AgentBookingResponse;
}

/** Plain-language reasons, whatever the API wrote (FE-23, FE-25). / Motivos en lenguaje claro, sin importar lo que escribió la API. */
export function explain(e: unknown, mode: Mode, deciding = false): string {
  const status = e instanceof ApiProblem ? e.status : -1;
  switch (status) {
    case 404:
      return deciding
        ? 'La propuesta venció o ya fue resuelta. No se creó nada: pedila de nuevo.'
        : 'El asistente no está activado en este entorno.';
    case 503:
      return 'El asistente no está disponible por ahora. Probá de nuevo en un rato.';
    case 429:
      return mode === 'agent'
        ? 'Se agotó el tope de uso del asistente por esta hora. Probá más tarde.'
        : 'Hiciste muchas preguntas seguidas. Esperá un momento y reintentá.';
    case 400:
      return e instanceof ApiProblem && e.problem.detail ? e.problem.detail : 'No pudimos entender el texto. Reformulalo.';
    case 0:
      return 'No pudimos comunicarnos con el servidor. Revisá tu conexión.';
    default:
      return e instanceof ApiProblem && e.problem.title ? e.problem.title : 'Algo salió mal. Intentá de nuevo.';
  }
}

function when(p: AgentProposalResponse): string {
  const zone = { timeZone: p.timeZone };
  const day = new Intl.DateTimeFormat('es-AR', { dateStyle: 'full', ...zone }).format(new Date(p.start));
  const time = new Intl.DateTimeFormat('es-AR', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23', ...zone });
  return `${day}, de ${time.format(new Date(p.start))} a ${time.format(new Date(p.end))}`;
}

/**
 * UC-188 (FE-23 to FE-26): support assistant. The answer comes with its sources; with no evidence the screen says so. Booking mode: the agent proposes one booking
 * and waits: Approve books exactly what is shown, Reject books nothing. The conversation lives only in this component's state: it is not stored, and the text of
 * the requests never goes to telemetry (FE-30).
 * UC-188: asistente de soporte y modo reserva con aprobación. La conversación vive solo en el estado del componente: no se guarda y el texto nunca va a la telemetría (FE-30).
 */
export function AssistantPage() {
  const api = useApi();
  const tenantId = useAuth().tenantId ?? '';
  const nextId = useRef(1);
  const [turns, setTurns] = useState<Turn[]>([]);
  const [busy, setBusy] = useState(false);
  const [mode, setMode] = useState<Mode>('ask');
  const [question, setQuestion] = useState('');
  const [showError, setShowError] = useState(false);
  const [focusId, setFocusId] = useState<number | null>(null);

  const agent = mode === 'agent';
  const text = question.trim();
  const questionError = !text ? 'Escribí una pregunta' : question.length > 500 ? 'El texto puede tener hasta 500 caracteres' : null;

  const patch = (id: number, change: Partial<Turn>) =>
    setTurns((l) => l.map((t) => (t.id === id ? { ...t, ...change } : t)));

  // The result of a decision is announced and receives the focus (FE-29). / El resultado de una decisión se anuncia y recibe el foco (FE-29).
  useEffect(() => {
    if (focusId !== null) document.getElementById(`result-${focusId}`)?.focus();
  }, [focusId, turns]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    if (questionError) {
      setShowError(true);
      return;
    }
    const turn: Turn = { id: nextId.current++, mode, question: text, pending: true, citations: [] };
    setTurns((l) => [...l, turn]);
    setBusy(true);
    setQuestion('');
    setShowError(false);
    try {
      if (mode === 'agent') {
        const run = await api.startAssistantAgent(tenantId, { request: text });
        patch(turn.id, {
          pending: false,
          answer: run.answer,
          citations: run.citations,
          grounded: true,
          threadId: run.status === 'awaitingApproval' ? run.threadId : undefined,
          proposal: run.proposal,
          booking: run.booking,
        });
      } else {
        const a = await api.askAssistant(tenantId, { question: text });
        patch(turn.id, { pending: false, answer: a.answer, grounded: a.grounded, citations: a.citations });
      }
    } catch (err) {
      patch(turn.id, { pending: false, error: explain(err, mode) });
    } finally {
      setBusy(false);
    }
  }

  async function decide(turn: Turn, approve: boolean) {
    if (!turn.threadId || turn.deciding) return;
    patch(turn.id, { deciding: true });
    try {
      const run = await api.decideAssistantAgent(tenantId, turn.threadId, { approve });
      patch(turn.id, {
        deciding: false,
        answer: run.answer,
        threadId: undefined,
        proposal: undefined,
        booking: run.booking,
        citations: run.citations,
      });
    } catch (err) {
      patch(turn.id, {
        deciding: false,
        threadId: undefined,
        proposal: undefined,
        pending: false,
        error: explain(err, 'agent', true),
      });
    }
    setFocusId(turn.id);
  }

  return (
    <>
      <h1>Asistente</h1>
      <p className="meta">
        Responde con las políticas de tu espacio y cita sus fuentes, o te propone una reserva que solo se crea si la
        aprobás. La conversación no se guarda.
      </p>

      <ol className="chat" aria-label="Conversación" aria-live="polite">
        {turns.map((t) => (
          <li className="card" data-testid="turn" key={t.id}>
            <p className="question">
              <strong>Vos:</strong> <span data-testid="question">{t.question}</span>
            </p>
            {t.pending ? (
              <p role="status">{t.mode === 'agent' ? 'Buscando un horario libre…' : 'Buscando en las políticas…'}</p>
            ) : t.error ? (
              <p className="alert" role="alert" data-testid="assistant-error">
                {t.error}
              </p>
            ) : (
              <>
                <p>
                  <strong>Asistente:</strong>{' '}
                  <span data-testid="answer" id={`result-${t.id}`} tabIndex={-1}>
                    {t.answer}
                  </span>
                </p>
                {t.proposal && !t.booking && t.threadId && (
                  <section className="card" aria-label="Propuesta de reserva" data-testid="proposal">
                    <h2>Propuesta de reserva</h2>
                    <dl>
                      <dt>Espacio</dt>
                      <dd data-testid="proposal-space">{t.proposal.spaceName}</dd>
                      <dt>Día y horario</dt>
                      <dd data-testid="proposal-when">{when(t.proposal)}</dd>
                      <dt>Personas</dt>
                      <dd>{t.proposal.attendees}</dd>
                    </dl>
                    {t.proposal.adjusted && (
                      <p className="meta" data-testid="proposal-adjusted">
                        El horario que pediste no estaba libre: este es el más cercano.
                      </p>
                    )}
                    <p className="meta">No se crea nada hasta que aprobés.</p>
                    <button type="button" disabled={t.deciding} onClick={() => decide(t, true)}>
                      Aprobar
                    </button>
                    <button type="button" disabled={t.deciding} onClick={() => decide(t, false)}>
                      Rechazar
                    </button>
                  </section>
                )}
                {t.mode === 'ask' && !t.grounded && (
                  <p className="meta" data-testid="no-evidence">
                    No encontramos evidencia en las políticas, así que no inventamos una respuesta. Consultá con el
                    operador de tu sede.
                  </p>
                )}
                {t.citations.length > 0 && (
                  <ul className="citations" aria-label="Fuentes">
                    {t.citations.map((c) => (
                      <li data-testid="citation" key={c.source}>
                        <code>{c.source}</code> <span className="meta">{c.snippet}</span>
                      </li>
                    ))}
                  </ul>
                )}
              </>
            )}
          </li>
        ))}
      </ol>

      <form onSubmit={submit} aria-label="Hablar con el asistente">
        <fieldset>
          <legend>Qué querés hacer</legend>
          <label>
            <input type="radio" name="mode" value="ask" checked={!agent} onChange={() => setMode('ask')} />
            Preguntar sobre políticas
          </label>
          <label>
            <input type="radio" name="mode" value="agent" checked={agent} onChange={() => setMode('agent')} />
            Reservar un espacio (con tu aprobación)
          </label>
        </fieldset>
        <label>
          {agent ? 'Tu pedido de reserva' : 'Tu pregunta'}
          <textarea rows={3} value={question} onChange={(e) => setQuestion(e.target.value)} aria-describedby="q-help" />
        </label>
        <p id="q-help" className="meta">
          {agent ? 'Por ejemplo: una sala para 4 personas mañana a las 15:00 por una hora. ' : ''}Hasta 500 caracteres. No
          escribas datos personales.
        </p>
        {showError && questionError && (
          <p className="field-error" role="alert">
            {questionError}
          </p>
        )}
        <button type="submit" disabled={busy}>
          {agent ? 'Pedir reserva' : 'Preguntar'}
        </button>
      </form>
    </>
  );
}
