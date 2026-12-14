// Azure settings (step 12, FE-17): the API on Container Apps and Entra ID as the identity provider. Replace the <placeholders> with the values that tools/entra/setup.ps1 and the Bicep outputs print.
// Config de Azure (paso 12, FE-17): la API en Container Apps y Entra ID como proveedor de identidad. Reemplazar los <marcadores> por lo que imprimen tools/entra/setup.ps1 y las salidas de Bicep.
// No secrets: the client is a public SPA registration (authorization code + PKCE); there is no client secret to put here, and none may be added.
// Sin secretos: el cliente es un registro SPA público (código de autorización + PKCE); no hay client secret para poner acá y no se debe agregar ninguno.
export const environment = {
  version: 'dev',
  apiBaseUrl: 'https://<api-fqdn>',
  // Browser telemetry (step 14, FE-21): OTLP/HTTP endpoint of the collector; empty = off, nothing is sent. / Telemetría del navegador (paso 14, FE-21): endpoint OTLP/HTTP del collector; vacío = apagada, no se envía nada.
  telemetry: { otlpEndpoint: '' },
  oidc: {
    issuer: 'https://login.microsoftonline.com/<tenant-id>/v2.0',
    clientId: '<spa-client-id>',
    scope: 'openid profile offline_access api://<api-client-id>/access_as_user',
    requireHttps: true,
    // Entra ID emits the tenant and member as directory-extension claims named extn.tenantId and extn.memberId (verified on a real token, as one-element arrays); the API maps them (Auth:TenantClaim, Auth:MemberClaim). The front reads the same names.
    // Entra ID emite el tenant y el miembro como claims de extensión de directorio llamados extn.tenantId y extn.memberId (verificado en un token real, como arreglos de un elemento); la API los mapea (Auth:TenantClaim, Auth:MemberClaim). El front lee los mismos nombres.
    claims: { tenant: 'extn.tenantId', member: 'extn.memberId' },
  },
};
