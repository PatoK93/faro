// Dev settings: API on localhost and the local Keycloak (tools/keycloak/docker-compose.yml); the realm's synthetic users carry the seeded tenant and member ids.
// Config de desarrollo: API en localhost y el Keycloak local (tools/keycloak/docker-compose.yml); los usuarios sintéticos del realm llevan los ids del tenant y miembro de la semilla.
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
