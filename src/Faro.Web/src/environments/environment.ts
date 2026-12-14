// Default settings (the containers of steps 11: compose and kind): API and Keycloak on localhost.
// Config por defecto (los contenedores del paso 11: compose y kind): API y Keycloak en localhost.
// For Azure use `ng build --configuration azure` (environment.azure.ts). No secrets here: the OIDC client is public (authorization code + PKCE). Tenant and member come from the token claims (step 10).
// Para Azure usar `ng build --configuration azure` (environment.azure.ts). Sin secretos acá: el cliente OIDC es público (authorization code + PKCE). El tenant y el miembro salen de los claims del token (paso 10).
// Overridable at runtime by /config.json (step 13, FE-19): see core/runtime-config.ts. / Se puede pisar en runtime con /config.json (paso 13, FE-19).
export const environment = {
  version: 'dev',
  apiBaseUrl: 'http://localhost:5080',
  // Browser telemetry (step 14, FE-21): OTLP/HTTP endpoint of the collector; empty = off, nothing is sent. / Telemetría del navegador (paso 14, FE-21): endpoint OTLP/HTTP del collector; vacío = apagada, no se envía nada.
  telemetry: { otlpEndpoint: '' },
  oidc: {
    issuer: 'http://localhost:8180/realms/faro',
    clientId: 'faro-web',
    scope: 'openid profile',
    requireHttps: false,
    claims: { tenant: 'tenant_id', member: 'member_id' },
  },
};
