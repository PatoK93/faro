import { HttpErrorResponse } from '@angular/common/http';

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

/** Normalized API failure: the UI shows it, never a raw HttpErrorResponse. / Falla normalizada: la UI la muestra, nunca un HttpErrorResponse crudo. */
export class ApiProblem extends Error {
  constructor(
    readonly status: number,
    readonly problem: ProblemDetails,
  ) {
    super(problem.detail ?? problem.title ?? 'API error');
    this.name = 'ApiProblem';
  }

  /** Stable business code (e.g. SpaceNotAvailable) when the API sent one. / Código de negocio estable si la API lo envió. */
  get code(): string | undefined {
    return this.problem.code;
  }
}

/**
 * status 0 = the browser got no answer (API down, or CORS blocked it): the body is empty, so we explain it ourselves.
 * status 0 = el navegador no recibió respuesta (API caída o bloqueada por CORS): no hay cuerpo, lo explicamos nosotros.
 */
export function toApiProblem(e: HttpErrorResponse, body: unknown = e.error): ApiProblem {
  if (e.status === 0) {
    return new ApiProblem(0, {
      title: 'Sin conexión con la API',
      detail:
        'No pudimos comunicarnos con el servidor. Revisá tu conexión o intentá de nuevo en unos minutos.',
    });
  }
  if (isProblem(body)) {
    return new ApiProblem(e.status, body);
  }
  if (e.status === 429) {
    return new ApiProblem(429, {
      title: 'Demasiados pedidos',
      detail: 'Hiciste muchos pedidos seguidos. Esperá un momento y reintentá.',
    });
  }
  return new ApiProblem(e.status, {
    title: 'Error inesperado',
    detail: `La API respondió ${e.status}.`,
  });
}

function isProblem(body: unknown): body is ProblemDetails {
  return typeof body === 'object' && body !== null && ('title' in body || 'detail' in body);
}
