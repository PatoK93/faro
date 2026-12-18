/** RFC 9457 Problem Details as the Faro API sends it. / Problem Details (RFC 9457) como los envía la API de Faro. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  rule?: string;
  correlationId?: string;
}

/** Normalized API failure: screens show it, never a raw Response (FE-28). / Falla normalizada: las pantallas la muestran, nunca un Response crudo (FE-28). */
export class ApiProblem extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? 'API error');
    this.name = 'ApiProblem';
    this.status = status;
    this.problem = problem;
  }

  /** Stable business code (e.g. SpaceNotAvailable) when the API sent one. / Código de negocio estable si la API lo envió. */
  get code(): string | undefined {
    return this.problem.code;
  }
}

function isProblem(body: unknown): body is ProblemDetails {
  return typeof body === 'object' && body !== null && ('title' in body || 'detail' in body);
}

/**
 * status 0 = the browser got no answer (API down, or CORS blocked it): the body is empty, so we explain it ourselves.
 * status 0 = el navegador no recibió respuesta (API caída o bloqueada por CORS): no hay cuerpo, lo explicamos nosotros.
 * Same wording as the Angular front (FE-01, FE-14). / Mismos textos que el front Angular.
 */
export function toApiProblem(status: number, body?: unknown): ApiProblem {
  if (status === 0) {
    return new ApiProblem(0, {
      title: 'Sin conexión con la API',
      detail:
        'No pudimos comunicarnos con el servidor. Revisá tu conexión o intentá de nuevo en unos minutos.',
    });
  }
  if (status === 401) {
    return new ApiProblem(401, { title: 'Tu sesión venció', detail: 'Ingresá de nuevo para seguir.' });
  }
  // A 403 with a business code keeps its own explanation; one without it is a permission failure. / Un 403 con código de negocio conserva su explicación; sin código es falla de permisos.
  if (status === 403 && !(isProblem(body) && body.code)) {
    return new ApiProblem(403, {
      title: 'No tenés permiso para esto',
      detail:
        'Tu cuenta no puede hacer esta acción. Si creés que es un error, hablá con un administrador.',
    });
  }
  if (isProblem(body)) {
    return new ApiProblem(status, body);
  }
  if (status === 429) {
    return new ApiProblem(429, {
      title: 'Demasiados pedidos',
      detail: 'Hiciste muchos pedidos seguidos. Esperá un momento y reintentá.',
    });
  }
  return new ApiProblem(status, {
    title: 'Error inesperado',
    detail: `La API respondió ${status}.`,
  });
}
