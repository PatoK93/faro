import { ApiProblem, toApiProblem } from './problem';

describe('toApiProblem (FE-28, FE-14)', () => {
  it('explains a missing answer (status 0) in plain language', () => {
    const p = toApiProblem(0);
    expect(p.status).toBe(0);
    expect(p.problem.title).toBe('Sin conexión con la API');
  });

  it('explains 401 and 403 without the API wording', () => {
    expect(toApiProblem(401, { title: 'Unauthorized' }).problem.title).toBe('Tu sesión venció');
    expect(toApiProblem(403, { title: 'Forbidden' }).problem.title).toBe('No tenés permiso para esto');
  });

  it('keeps a 403 that carries a business code', () => {
    const p = toApiProblem(403, { title: 'Tenant suspendido', code: 'TenantSuspended', rule: 'BR-02' });
    expect(p).toBeInstanceOf(ApiProblem);
    expect(p.code).toBe('TenantSuspended');
    expect(p.problem.rule).toBe('BR-02');
  });

  it('passes Problem Details through and explains 429 and unknown bodies', () => {
    expect(toApiProblem(409, { title: 'Conflicto', detail: 'Ocupado', code: 'SpaceNotAvailable' }).message).toBe('Ocupado');
    expect(toApiProblem(429, 'x').problem.title).toBe('Demasiados pedidos');
    expect(toApiProblem(500, '').problem.detail).toBe('La API respondió 500.');
  });
});
