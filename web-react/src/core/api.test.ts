import { createTransport, isApiCall } from './api';
import { ApiProblem } from './problem';

const API = 'http://localhost:5080';
const res = (status: number, body?: unknown) =>
  new Response(body === undefined ? null : JSON.stringify(body), { status });

function setup(responses: Response[], token: { value: string | null } = { value: 'tok1' }) {
  const calls: { url: string; auth: string | null }[] = [];
  const fetchFn = vi.fn(async (url: RequestInfo | URL, init?: RequestInit) => {
    calls.push({ url: String(url), auth: new Headers(init?.headers).get('Authorization') });
    return responses.shift() ?? res(200, {});
  }) as unknown as typeof fetch;
  const tokens = {
    token: () => token.value,
    refresh: vi.fn(async () => {
      token.value = 'tok2';
    }),
    login: vi.fn(),
  };
  return { calls, tokens, transport: createTransport(tokens, fetchFn) };
}

describe('API transport (FE-12, FE-14, FE-28)', () => {
  it('matches exactly the API origin', () => {
    expect(isApiCall(`${API}/api/v1/x`, API)).toBe(true);
    expect(isApiCall(`${API}.evil.test/api`, API)).toBe(false);
  });

  it('sends the token to the API and never to another host', async () => {
    const { transport, calls } = setup([res(200, {}), res(200, {})]);
    await transport.fetch(`${API}/api/v1/a`);
    await transport.fetch('http://other.test/b');
    expect(calls[0]?.auth).toBe('Bearer tok1');
    expect(calls[1]?.auth).toBeNull();
  });

  it('renews the token once on a 401 and repeats the call', async () => {
    const { transport, calls, tokens } = setup([res(401), res(200, { ok: true })]);
    const r = await transport.fetch(`${API}/api/v1/a`);
    expect(r.status).toBe(200);
    expect(tokens.refresh).toHaveBeenCalledTimes(1);
    expect(calls.map((c) => c.auth)).toEqual(['Bearer tok1', 'Bearer tok2']);
  });

  it('goes back to login when the renewal fails', async () => {
    const { transport, tokens } = setup([res(401), res(401)]);
    tokens.refresh.mockRejectedValueOnce(new Error('no'));
    await expect(transport.fetch(`${API}/api/v1/a`)).rejects.toMatchObject({ status: 401 });
    expect(tokens.login).toHaveBeenCalled();
  });

  it('turns an error body into an ApiProblem with its stable code', async () => {
    const { transport } = setup([res(409, { title: 'Ocupado', detail: 'No hay lugar', code: 'SpaceNotAvailable', rule: 'BR-05' })]);
    const e = await transport.fetch(`${API}/api/v1/a`).catch((x: unknown) => x);
    expect(e).toBeInstanceOf(ApiProblem);
    expect(e).toMatchObject({ status: 409, code: 'SpaceNotAvailable' });
  });

  it('answers status 0 when the browser got no answer', async () => {
    const tokens = { token: () => null, refresh: async () => undefined, login: () => undefined };
    const transport = createTransport(tokens, (() => Promise.reject(new TypeError('failed'))) as unknown as typeof fetch);
    await expect(transport.fetch(`${API}/x`)).rejects.toMatchObject({ status: 0 });
  });
});
