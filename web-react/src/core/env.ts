/**
 * Default settings: API and Keycloak on localhost, the same ones the Angular front uses. No secrets: the OIDC client is public (authorization code + PKCE).
 * Config por defecto: API y Keycloak en localhost, los mismos del front Angular. Sin secretos: el cliente OIDC es público (authorization code + PKCE).
 * /config.json overrides them at runtime, so one image serves every environment (FE-19). / /config.json los pisa en runtime: una imagen sirve a todos los entornos (FE-19).
 */
export const environment = {
  version: 'dev',
  apiBaseUrl: 'http://localhost:5080',
  /** Browser telemetry is off by default (FE-21, FE-30). / La telemetría del navegador viene apagada (FE-21, FE-30). */
  telemetry: { otlpEndpoint: '' },
  oidc: {
    issuer: 'http://localhost:8180/realms/faro',
    clientId: 'faro-web',
    scope: 'openid profile',
    requireHttps: false,
    claims: { tenant: 'tenant_id', member: 'member_id' },
  },
};

export type Environment = typeof environment;

interface RuntimeConfig {
  version?: string;
  apiBaseUrl?: string;
  telemetry?: { otlpEndpoint?: string };
  oidc?: Partial<Environment['oidc']>;
}

const keys = ['issuer', 'clientId', 'scope', 'requireHttps'] as const;

/** Merges /config.json into the environment before the app starts. A missing or invalid file keeps the defaults; only known keys are read. / Mezcla /config.json antes de arrancar. Si falta o es inválido quedan los valores por defecto; solo se leen claves conocidas. */
export async function loadRuntimeConfig(
  fetchFn: typeof fetch = fetch,
  target: Environment = environment,
): Promise<void> {
  try {
    const res = await fetchFn('/config.json', { cache: 'no-store' });
    if (!res.ok) return;
    const cfg = (await res.json()) as RuntimeConfig;
    if (typeof cfg.version === 'string') target.version = cfg.version;
    if (typeof cfg.apiBaseUrl === 'string') target.apiBaseUrl = cfg.apiBaseUrl.replace(/\/$/, '');
    if (typeof cfg.telemetry?.otlpEndpoint === 'string') target.telemetry.otlpEndpoint = cfg.telemetry.otlpEndpoint;
    for (const k of keys) {
      const v = cfg.oidc?.[k];
      if (typeof v === typeof target.oidc[k]) (target.oidc as Record<string, unknown>)[k] = v;
    }
  } catch {
    // keep the defaults / se mantienen los valores por defecto
  }
}
