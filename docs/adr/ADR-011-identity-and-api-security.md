# ADR-011: Identity with OIDC and API authorization / Identidad con OIDC y autorización de la API

Status: current

Date / Fecha: 2026-12-11 · Step / Paso: 10 (v0.10) · Spec: UC-70..79, BR-60..62, FE-11..14, NFR-06, NFR-25..30

## Context / Contexto

**EN:** Until step 9 the tenant and the actor came from the client (route, header, body). Any caller could be anyone.
**ES:** Hasta el paso 9 el tenant y el actor venían del cliente (ruta, cabecera, cuerpo). Cualquiera podía ser cualquiera.

## Decision / Decisión

**EN:** Keycloak (local Docker, realm imported from `tools/keycloak`) issues tokens by authorization code + PKCE. The API validates JWTs (JwtBearer), reads `roles`, `tenant_id` and `member_id` from the token and applies policies per endpoint plus a fallback policy. The route `tenantId` must equal the token claim. Who cancels comes from the role, not the body. Rate limit per token subject. Billing is protected by a service key. Front uses `angular-oauth2-oidc`, token in sessionStorage. Entra ID replaces Keycloak in step 12 (same JWT contract).
**ES:** Keycloak (Docker local, realm importado de `tools/keycloak`) emite tokens por authorization code + PKCE. La API valida JWT (JwtBearer), lee `roles`, `tenant_id` y `member_id` del token y aplica políticas por endpoint más una política de respaldo. El `tenantId` de la ruta debe igualar el claim. Quién cancela sale del rol, no del cuerpo. Rate limit por sujeto del token. Facturación se protege con clave de servicio. El front usa `angular-oauth2-oidc`, token en sessionStorage. Entra ID reemplaza a Keycloak en el paso 12 (mismo contrato JWT).

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Own login with passwords / Login propio | Storing passwords is a risk we do not need. / Guardar claves es un riesgo innecesario. |
| Entra ID now / Entra ID ahora | Needs a paid-tenant setup; step 12 covers it. / Requiere tenant; lo cubre el paso 12. |
| Tokens in cookies (BFF) / Tokens en cookies (BFF) | Better against XSS but adds a server; noted as next option. / Mejor contra XSS pero suma un servidor; queda como opción. |
| `platform` role now / Rol plataforma ahora | Decision pending; shortcut BR-60 documented. / Decisión pendiente; atajo BR-60 documentado. |
