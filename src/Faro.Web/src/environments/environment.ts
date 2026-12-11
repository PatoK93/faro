// Production settings: replace apiBaseUrl and oidc.issuer with the deployed API and identity provider in step 12 (Static Web Apps Free has no proxy, so the API enables CORS).
// Config de producción: reemplazar apiBaseUrl y oidc.issuer por la API y el proveedor de identidad desplegados en el paso 12 (Static Web Apps Free no tiene proxy, por eso la API habilita CORS).
// No secrets here: the OIDC client is public (authorization code + PKCE). Tenant and member come from the token claims (step 10).
// Sin secretos acá: el cliente OIDC es público (authorization code + PKCE). El tenant y el miembro salen de los claims del token (paso 10).
export const environment = {
  apiBaseUrl: 'http://localhost:5080',
  oidc: {
    issuer: 'http://localhost:8180/realms/faro',
    clientId: 'faro-web',
    requireHttps: false,
  },
};
