import { Component, computed, input } from '@angular/core';
import { ApiProblem } from '../core/api-problem';

/**
 * Shows an API failure (Problem Details) with its stable code and rule id. role="alert" announces it to screen readers.
 * Muestra una falla de la API (Problem Details) con su código estable y regla. role="alert" la anuncia a lectores de pantalla.
 */
@Component({
  selector: 'app-problem-alert',
  template: `
    @if (problem(); as p) {
      <div class="alert" role="alert" data-testid="problem-alert">
        <strong>{{ p.problem.title ?? 'Error' }}</strong>
        @if (p.problem.detail) {
          <p>{{ p.problem.detail }}</p>
        }
        @if (p.code) {
          <p class="meta">
            Código: <code>{{ p.code }}</code>
            @if (p.problem.rule) {
              · Regla: <code>{{ p.problem.rule }}</code>
            }
          </p>
        }
      </div>
    }
  `,
})
export class ProblemAlert {
  readonly error = input<unknown>();
  protected readonly problem = computed<ApiProblem | null>(() => {
    const e = this.error();
    if (!e) {
      return null;
    }
    return e instanceof ApiProblem
      ? e
      : new ApiProblem(0, {
          title: 'Error inesperado',
          detail: 'Algo salió mal. Intentá de nuevo.',
        });
  });
}
