import { loadRuntimeConfig, type Environment } from './env';

const base = (): Environment => ({
  version: 'dev',
  apiBaseUrl: 'http://localhost:5080',
  telemetry: { otlpEndpoint: '' },
  oidc: { issuer: 'http://kc/realms/faro', clientId: 'faro-web', scope: 'openid', requireHttps: false, claims: { tenant: 't', member: 'm' } },
});
const file = (body: unknown, ok = true) => (async () => ({ ok, json: async () => body })) as unknown as typeof fetch;

describe('loadRuntimeConfig (FE-19)', () => {
  it('overrides only known keys of the same type', async () => {
    const env = base();
    await loadRuntimeConfig(file({ version: '0.23', apiBaseUrl: 'https://api.test/', oidc: { clientId: 'x', requireHttps: 'no', evil: 1 } }), env);
    expect(env.version).toBe('0.23');
    expect(env.apiBaseUrl).toBe('https://api.test');
    expect(env.oidc.clientId).toBe('x');
    expect(env.oidc.requireHttps).toBe(false);
    expect('evil' in env.oidc).toBe(false);
  });

  it('keeps the defaults when the file is missing or invalid', async () => {
    const a = base();
    await loadRuntimeConfig(file({}, false), a);
    const b = base();
    await loadRuntimeConfig((async () => Promise.reject(new Error('x'))) as unknown as typeof fetch, b);
    expect(a).toEqual(base());
    expect(b).toEqual(base());
  });
});
