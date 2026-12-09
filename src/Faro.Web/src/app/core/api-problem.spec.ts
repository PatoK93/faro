import { HttpErrorResponse } from '@angular/common/http';
import { toApiProblem } from './api-problem';

describe('toApiProblem', () => {
  it('keeps the Problem Details of a business rule error, with its stable code', () => {
    const e = new HttpErrorResponse({
      status: 409,
      error: {
        title: 'A business rule was violated',
        detail: 'Space taken',
        code: 'SpaceNotAvailable',
        rule: 'BR-06',
      },
    });
    const p = toApiProblem(e);
    expect(p.status).toBe(409);
    expect(p.code).toBe('SpaceNotAvailable');
    expect(p.problem.rule).toBe('BR-06');
    expect(p.message).toBe('Space taken');
  });

  it('explains status 0 (no answer: API down or blocked by CORS)', () => {
    const p = toApiProblem(new HttpErrorResponse({ status: 0 }));
    expect(p.problem.title).toBe('Sin conexión con la API');
  });

  it('maps a 429 without body to a friendly message', () => {
    expect(toApiProblem(new HttpErrorResponse({ status: 429 })).problem.title).toBe(
      'Demasiados pedidos',
    );
  });

  it('falls back to a generic error for unknown bodies', () => {
    const p = toApiProblem(new HttpErrorResponse({ status: 500, error: 'boom' }));
    expect(p.problem.detail).toContain('500');
  });
});
