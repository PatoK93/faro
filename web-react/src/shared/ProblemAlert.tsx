import { ApiProblem } from '../core/problem';

/**
 * Shows an API failure (Problem Details) with its stable code and rule id (FE-28). role="alert" announces it to screen readers.
 * Muestra una falla de la API (Problem Details) con su código estable y regla (FE-28). role="alert" la anuncia a lectores de pantalla.
 */
export function ProblemAlert({ error }: { error: unknown }) {
  if (!error) return null;
  const p =
    error instanceof ApiProblem
      ? error
      : new ApiProblem(0, { title: 'Error inesperado', detail: 'Algo salió mal. Intentá de nuevo.' });
  return (
    <div className="alert" role="alert" data-testid="problem-alert">
      <strong>{p.problem.title ?? 'Error'}</strong>
      {p.problem.detail && <p>{p.problem.detail}</p>}
      {p.code && (
        <p className="meta">
          Código: <code>{p.code}</code>
          {p.problem.rule && (
            <>
              {' '}
              · Regla: <code>{p.problem.rule}</code>
            </>
          )}
        </p>
      )}
    </div>
  );
}
