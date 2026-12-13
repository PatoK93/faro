import { loadRuntimeConfig } from './runtime-config';
import { environment } from '../../environments/environment';

const fresh = () => structuredClone(environment);
const reply = (body: unknown, ok = true) =>
  (() => Promise.resolve({ ok, json: () => Promise.resolve(body) } as Response)) as typeof fetch;

describe('runtime config (FE-19)', () => {
  it('overrides the API URL, the identity provider and the version from /config.json', async () => {
    const t = fresh();
    await loadRuntimeConfig(
      reply({ version: '0.13.1+abc', apiBaseUrl: 'http://api.prod', oidc: { issuer: 'http://idp/realms/faro', requireHttps: true } }),
      t,
    );
    expect(t.version).toBe('0.13.1+abc');
    expect(t.apiBaseUrl).toBe('http://api.prod');
    expect(t.oidc.issuer).toBe('http://idp/realms/faro');
    expect(t.oidc.requireHttps).toBe(true);
    expect(t.oidc.clientId).toBe(environment.oidc.clientId);
  });

  it('keeps the build defaults when the file is missing, invalid or the request fails', async () => {
    for (const f of [reply({}, false), (() => Promise.reject(new Error('down'))) as typeof fetch, (() => Promise.resolve({ ok: true, json: () => Promise.reject(new Error('bad')) } as Response)) as typeof fetch]) {
      const t = fresh();
      await loadRuntimeConfig(f, t);
      expect(t).toEqual(environment);
    }
  });

  it('ignores unknown keys and wrong types, and never takes secrets (no client secret key exists)', async () => {
    const t = fresh();
    await loadRuntimeConfig(reply({ apiBaseUrl: 42, oidc: { clientSecret: 'x', clientId: 7 }, evil: 1 }), t);
    expect(t).toEqual(environment);
    expect(JSON.stringify(t).toLowerCase()).not.toContain('clientsecret');
  });
});
