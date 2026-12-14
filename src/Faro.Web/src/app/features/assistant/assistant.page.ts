import { Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { form, FormField, maxLength, required } from '@angular/forms/signals';
import { CitationResponse, FaroApiClient } from '../../api/faro-api.generated';
import { ApiProblem } from '../../core/api-problem';
import { Session } from '../../core/session';

interface Turn {
  readonly id: number;
  readonly question: string;
  pending: boolean;
  answer?: string;
  grounded?: boolean;
  citations: CitationResponse[];
  error?: string;
}

/**
 * FE-23, FE-24: support assistant. The answer comes with its sources; when there is no evidence the screen says so. The conversation lives only in this
 * component (a signal): it is not stored, and the text of the questions never goes to telemetry.
 * FE-23, FE-24: asistente de soporte. La respuesta viene con sus fuentes; si no hay evidencia, la pantalla lo dice. La conversación vive solo en este
 * componente (un signal): no se guarda y el texto de las preguntas nunca va a la telemetría.
 */
@Component({
  selector: 'app-assistant-page',
  imports: [FormField],
  template: `
    <h1>Asistente</h1>
    <p class="meta">
      Responde con las políticas de tu espacio y cita sus fuentes. La conversación no se guarda.
    </p>

    <ol class="chat" aria-label="Conversación" aria-live="polite">
      @for (t of turns(); track t.id) {
        <li class="card" data-testid="turn">
          <p class="question">
            <strong>Vos:</strong> <span data-testid="question">{{ t.question }}</span>
          </p>
          @if (t.pending) {
            <p role="status">Buscando en las políticas…</p>
          } @else if (t.error) {
            <p class="alert" role="alert" data-testid="assistant-error">{{ t.error }}</p>
          } @else {
            <p>
              <strong>Asistente:</strong> <span data-testid="answer">{{ t.answer }}</span>
            </p>
            @if (!t.grounded) {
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

    <form (submit)="$event.preventDefault(); ask()" aria-label="Preguntar al asistente">
      <label>
        Tu pregunta
        <textarea rows="3" [formField]="f.question" aria-describedby="q-help"></textarea>
      </label>
      <p id="q-help" class="meta">Hasta 500 caracteres. No escribas datos personales.</p>
      @for (e of f.question().errors(); track e.kind) {
        <p class="field-error" role="alert">{{ e.message }}</p>
      }
      <button type="submit" [disabled]="busy()">Preguntar</button>
    </form>
  `,
})
export class AssistantPage {
  private readonly api = inject(FaroApiClient);
  private readonly session = inject(Session);
  private nextId = 1;

  protected readonly turns = signal<Turn[]>([]);
  protected readonly busy = signal(false);
  private readonly model = signal({ question: '' });
  protected readonly f = form(this.model, (p) => {
    required(p.question, { message: 'Escribí una pregunta' });
    maxLength(p.question, 500, { message: 'La pregunta puede tener hasta 500 caracteres' });
  });

  protected async ask(): Promise<void> {
    const question = this.model().question.trim();
    if (!question || this.busy() || !this.f().valid()) {
      return;
    }
    const turn: Turn = { id: this.nextId++, question, pending: true, citations: [] };
    this.turns.update((l) => [...l, turn]);
    this.busy.set(true);
    this.model.set({ question: '' });
    try {
      const a = await firstValueFrom(this.api.askAssistant(this.session.tenantId, { question }));
      this.patch(turn.id, {
        pending: false,
        answer: a.answer,
        grounded: a.grounded,
        citations: a.citations,
      });
    } catch (e) {
      this.patch(turn.id, { pending: false, error: explain(e) });
    } finally {
      this.busy.set(false);
    }
  }

  private patch(id: number, change: Partial<Turn>): void {
    this.turns.update((l) => l.map((t) => (t.id === id ? { ...t, ...change } : t)));
  }
}

/** Plain-language reasons, whatever the API wrote (FE-23). / Motivos en lenguaje claro, sin importar lo que escribió la API. */
function explain(e: unknown): string {
  const status = e instanceof ApiProblem ? e.status : -1;
  switch (status) {
    case 404:
      return 'El asistente no está activado en este entorno.';
    case 503:
      return 'El asistente no está disponible por ahora. Probá de nuevo en un rato.';
    case 429:
      return 'Hiciste muchas preguntas seguidas. Esperá un momento y reintentá.';
    case 400:
      return e instanceof ApiProblem && e.problem.detail
        ? e.problem.detail
        : 'No pudimos entender la pregunta. Reformulala.';
    case 0:
      return 'No pudimos comunicarnos con el servidor. Revisá tu conexión.';
    default:
      return e instanceof ApiProblem && e.problem.title
        ? e.problem.title
        : 'Algo salió mal. Intentá de nuevo.';
  }
}
