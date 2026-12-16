import { Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { form, FormField, maxLength, required } from '@angular/forms/signals';
import {
  AgentBookingResponse,
  AgentProposalResponse,
  CitationResponse,
  FaroApiClient,
} from '../../api/faro-api.generated';
import { ApiProblem } from '../../core/api-problem';
import { Session } from '../../core/session';

type Mode = 'ask' | 'agent';

interface Turn {
  readonly id: number;
  readonly mode: Mode;
  readonly question: string;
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

/**
 * FE-23, FE-24: support assistant. The answer comes with its sources; when there is no evidence the screen says so.
 * FE-25, FE-26: booking mode. The agent proposes one booking and waits: Approve books exactly what is shown, Reject books nothing.
 * The conversation lives only in this component (a signal): it is not stored, and the text of the requests never goes to telemetry.
 * FE-23 a FE-26: asistente de soporte y modo reserva con aprobación. La conversación vive solo en este componente: no se guarda y el texto nunca va a la telemetría.
 */
@Component({
  selector: 'app-assistant-page',
  imports: [FormField],
  template: `
    <h1>Asistente</h1>
    <p class="meta">
      Responde con las políticas de tu espacio y cita sus fuentes, o te propone una reserva que solo
      se crea si la aprobás. La conversación no se guarda.
    </p>

    <ol class="chat" aria-label="Conversación" aria-live="polite">
      @for (t of turns(); track t.id) {
        <li class="card" data-testid="turn">
          <p class="question">
            <strong>Vos:</strong> <span data-testid="question">{{ t.question }}</span>
          </p>
          @if (t.pending) {
            <p role="status">
              {{ t.mode === 'agent' ? 'Buscando un horario libre…' : 'Buscando en las políticas…' }}
            </p>
          } @else if (t.error) {
            <p class="alert" role="alert" data-testid="assistant-error">{{ t.error }}</p>
          } @else {
            <p>
              <strong>Asistente:</strong>
              <span data-testid="answer" [id]="'result-' + t.id" tabindex="-1">{{ t.answer }}</span>
            </p>
            @if (t.proposal && !t.booking && t.threadId) {
              <section class="card" aria-label="Propuesta de reserva" data-testid="proposal">
                <h2>Propuesta de reserva</h2>
                <dl>
                  <dt>Espacio</dt>
                  <dd data-testid="proposal-space">{{ t.proposal.spaceName }}</dd>
                  <dt>Día y horario</dt>
                  <dd data-testid="proposal-when">{{ when(t.proposal) }}</dd>
                  <dt>Personas</dt>
                  <dd>{{ t.proposal.attendees }}</dd>
                </dl>
                @if (t.proposal.adjusted) {
                  <p class="meta" data-testid="proposal-adjusted">
                    El horario que pediste no estaba libre: este es el más cercano.
                  </p>
                }
                <p class="meta">No se crea nada hasta que aprobés.</p>
                <button type="button" [disabled]="t.deciding" (click)="decide(t, true)">
                  Aprobar
                </button>
                <button type="button" [disabled]="t.deciding" (click)="decide(t, false)">
                  Rechazar
                </button>
              </section>
            }
            @if (t.mode === 'ask' && !t.grounded) {
              <p class="meta" data-testid="no-evidence">
                No encontramos evidencia en las políticas, así que no inventamos una respuesta.
                Consultá con el operador de tu sede.
              </p>
            }
            @if (t.citations.length > 0) {
              <ul class="citations" aria-label="Fuentes">
                @for (c of t.citations; track c.source) {
                  <li data-testid="citation">
                    <code>{{ c.source }}</code> <span class="meta">{{ c.snippet }}</span>
                  </li>
                }
              </ul>
            }
          }
        </li>
      }
    </ol>

    <form (submit)="$event.preventDefault(); submit()" aria-label="Hablar con el asistente">
      <fieldset>
        <legend>Qué querés hacer</legend>
        <label>
          <input
            type="radio"
            name="mode"
            value="ask"
            [checked]="!agentMode()"
            (change)="mode.set('ask')"
          />
          Preguntar sobre políticas
        </label>
        <label>
          <input
            type="radio"
            name="mode"
            value="agent"
            [checked]="agentMode()"
            (change)="mode.set('agent')"
          />
          Reservar un espacio (con tu aprobación)
        </label>
      </fieldset>
      <label>
        {{ agentMode() ? 'Tu pedido de reserva' : 'Tu pregunta' }}
        <textarea rows="3" [formField]="f.question" aria-describedby="q-help"></textarea>
      </label>
      <p id="q-help" class="meta">
        {{
          agentMode()
            ? 'Por ejemplo: una sala para 4 personas mañana a las 15:00 por una hora. '
            : ''
        }}Hasta 500 caracteres. No escribas datos personales.
      </p>
      @for (e of f.question().errors(); track e.kind) {
        <p class="field-error" role="alert">{{ e.message }}</p>
      }
      <button type="submit" [disabled]="busy()">
        {{ agentMode() ? 'Pedir reserva' : 'Preguntar' }}
      </button>
    </form>
  `,
})
export class AssistantPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  private nextId = 1;

  protected readonly turns = signal<Turn[]>([]);
  protected readonly busy = signal(false);
  protected readonly mode = signal<Mode>('ask');
  protected agentMode = () => this.mode() === 'agent';
  private readonly model = signal({ question: '' });
  protected readonly f = form(this.model, (p) => {
    required(p.question, { message: 'Escribí una pregunta' });
    maxLength(p.question, 500, { message: 'El texto puede tener hasta 500 caracteres' });
  });

  protected async submit(): Promise<void> {
    const question = this.model().question.trim();
    if (!question || this.busy() || !this.f().valid()) {
      return;
    }
    const mode = this.mode();
    const turn: Turn = { id: this.nextId++, mode, question, pending: true, citations: [] };
    this.turns.update((l) => [...l, turn]);
    this.busy.set(true);
    this.model.set({ question: '' });
    try {
      if (mode === 'agent') {
        const run = await firstValueFrom(
          this.api.startAssistantAgent(this.session.tenantId, { request: question }),
        );
        this.patch(turn.id, {
          pending: false,
          answer: run.answer,
          citations: run.citations,
          grounded: true,
          threadId: run.status === 'awaitingApproval' ? run.threadId : undefined,
          proposal: run.proposal,
          booking: run.booking,
        });
      } else {
        const a = await firstValueFrom(this.api.askAssistant(this.session.tenantId, { question }));
        this.patch(turn.id, {
          pending: false,
          answer: a.answer,
          grounded: a.grounded,
          citations: a.citations,
        });
      }
    } catch (e) {
      this.patch(turn.id, { pending: false, error: explain(e, mode) });
    } finally {
      this.busy.set(false);
    }
  }

  /** The person's decision: it resumes the paused run; the result is announced and receives the focus (FE-26). / La decisión reanuda la corrida; el resultado se anuncia y recibe el foco. */
  protected async decide(turn: Turn, approve: boolean): Promise<void> {
    if (!turn.threadId || turn.deciding) {
      return;
    }
    this.patch(turn.id, { deciding: true });
    try {
      const run = await firstValueFrom(
        this.api.decideAssistantAgent(this.session.tenantId, turn.threadId, { approve }),
      );
      this.patch(turn.id, {
        deciding: false,
        answer: run.answer,
        threadId: undefined,
        proposal: undefined,
        booking: run.booking,
        citations: run.citations,
      });
    } catch (e) {
      this.patch(turn.id, {
        deciding: false,
        threadId: undefined,
        proposal: undefined,
        pending: false,
        error: explain(e, 'agent', true),
      });
    }
    queueMicrotask(() => document.getElementById(`result-${turn.id}`)?.focus());
  }

  protected when(p: AgentProposalResponse): string {
    const zone = { timeZone: p.timeZone };
    const day = new Intl.DateTimeFormat('es-AR', { dateStyle: 'full', ...zone }).format(
      new Date(p.start),
    );
    const time = new Intl.DateTimeFormat('es-AR', {
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h23',
      ...zone,
    });
    return `${day}, de ${time.format(new Date(p.start))} a ${time.format(new Date(p.end))}`;
  }

  private patch(id: number, change: Partial<Turn>): void {
    this.turns.update((l) => l.map((t) => (t.id === id ? { ...t, ...change } : t)));
  }
}

/** Plain-language reasons, whatever the API wrote (FE-23, FE-25). / Motivos en lenguaje claro, sin importar lo que escribió la API. */
function explain(e: unknown, mode: Mode, deciding = false): string {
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
      return e instanceof ApiProblem && e.problem.detail
        ? e.problem.detail
        : 'No pudimos entender el texto. Reformulalo.';
    case 0:
      return 'No pudimos comunicarnos con el servidor. Revisá tu conexión.';
    default:
      return e instanceof ApiProblem && e.problem.title
        ? e.problem.title
        : 'Algo salió mal. Intentá de nuevo.';
  }
}
