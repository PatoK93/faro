import { environment } from '../../environments/environment';

/** Settings an environment may override at runtime. No secrets: the OIDC client is public. / Ajustes que un entorno puede pisar en runtime. Sin secretos: el cliente OIDC es público. */
export interface RuntimeConfig {
  version?: string;
  apiBaseUrl?: string;
  oidc?: Partial<typeof environment.oidc>;
  telemetry?: { otlpEndpoint?: string };
}

const keys = ['issuer', 'clientId', 'scope', 'requireHttps'] as const;

/**
 * Merges /config.json into `environment` before the app starts (FE-19): the same image serves dev and prod, only the file changes.
 * A missing or invalid file leaves the build defaults (local, compose and tests behave as before). Only known keys are read.
 * Mezcla /config.json en `environment` antes de arrancar (FE-19): la misma imagen sirve dev y prod, solo cambia el archivo.
 * Si falta o es inválido quedan los valores del build. Solo se leen claves conocidas.
 */
export async function loadRuntimeConfig(
  fetchFn: typeof fetch = fetch,
  target: typeof environment = environment,
): Promise<void> {
  try {
    const res = await fetchFn('/config.json', { cache: 'no-store' });
    if (!res.ok) return;
    const cfg = (await res.json()) as RuntimeConfig;
    if (typeof cfg.version === 'string') target.version = cfg.version;
    if (typeof cfg.apiBaseUrl === 'string') target.apiBaseUrl = cfg.apiBaseUrl;
    if (typeof cfg.telemetry?.otlpEndpoint === 'string') target.telemetry.otlpEndpoint = cfg.telemetry.otlpEndpoint;
    for (const k of keys) {
      const v = cfg.oidc?.[k];
      if (typeof v === typeof target.oidc[k]) (target.oidc as Record<string, unknown>)[k] = v;
    }
  } catch {
    // keep the defaults / se mantienen los valores por defecto
  }
}
