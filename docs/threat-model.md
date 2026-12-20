# Threat model (STRIDE) / Modelo de amenazas (STRIDE)

Status: current

**EN:** Scope: browser → API → SQL/Redis → Service Bus → Billing service, with Keycloak as identity provider. Trust boundaries: browser/API, API/Billing, API/identity provider. Date 2026-12-11, step 10. Whole-system view (front host, faro-ai, pipeline): `docs/security/threat-model.md` (step 21).
**ES:** Alcance: navegador → API → SQL/Redis → Service Bus → Facturación, con Keycloak como proveedor de identidad. Fronteras de confianza: navegador/API, API/Facturación, API/proveedor de identidad. Fecha 2026-12-11, paso 10.

| Flow / Flujo | S Spoofing | T Tampering | R Repudiation | I Info disclosure | D Denial of service | E Elevation |
|---|---|---|---|---|---|---|
| **Login** | Code + PKCE, no secret in the browser; strict redirect URI. Fake token → signature/issuer/audience checks. | Token signed (RS256/ES256 only; `alg none` and HS256 refused). | Provider logs sign-ins; API logs the rejection reason. | Token in sessionStorage, not localStorage; short lifetime + refresh. XSS is the residual risk (CSP on the API; Angular escaping). | Rate limit by IP when anonymous. | Roles and tenant come from the signed token only. |
| **Booking** | Subject from token. | Body fields fixed; tenant/role never read from the body. EF parametrised queries. | Correlation id and audit data on each booking and cancellation (who, role, reason). | Tenant from token + global filter; Member sees only own bookings (404 for others'). | Rate limit per `sub`, 256 KB body, `pageSize` cap. | Policies Tenant/Staff/Admin + fallback policy. |
| **Payment (saga)** | API → Billing needs the service key. | Messages versioned and validated; idempotent consumers (inbox). | Outbox/inbox keep a trace of each message. | Billing endpoints not reachable without the key. | Resilience handler (timeout, retry, breaker); dead-letter for poison. | Dead-letter admin needs TenantAdmin (API) or the service key (Billing). |
| **Messaging** | Broker access by connection string kept outside the repo. | Idempotency + version window. | Dead-letter retains failed messages. | Messages carry ids, not personal data beyond need. | Retry limits and dead-letter stop poison loops. | n/a |

## Residual risks / Riesgos residuales

| Risk / Riesgo | Why accepted for now / Por qué se acepta por ahora | Next / Siguiente |
|---|---|---|
| The platform operator (PlatformAdmin, BR-63, ADR-038) crosses tenants by design: it creates tenants, lists them with counts and opens Hangfire and dead letters. Closed since v0.30: a TenantAdmin of any tenant could do it (old BR-60 shortcut). / El operador de plataforma cruza tenants a propósito; cerrado desde v0.30: antes lo podía cualquier TenantAdmin. | It reads no tenant data and writes an audit line per call; Hangfire writes none, and there is no MFA or just-in-time elevation for it. | Support access with approval and time limit, MFA for the role, audit of Hangfire (TD-79). |
| XSS would expose the token in sessionStorage. / Un XSS expondría el token. | Angular escapes by default, no `innerHTML`. The front host now sends a strict CSP (step 21, F-01). | `connect-src` with the exact origins per environment (TD-47 closed). |
| Public OpenAPI and Scalar. / OpenAPI y Scalar públicos. | Contract is not secret; no data. | Restrict in production if desired. |
| Dev realm has a password-grant client `faro-tests`. / El realm de desarrollo tiene un cliente con password grant. | Local only, synthetic users. | Never import it outside local/CI. |
| Service key is a shared secret. / La clave de servicio es secreto compartido. | Fine for two services in one environment. | Managed identity / mTLS in step 12. |

## Cumplimiento / Compliance (concept level / a nivel de concepto)

**EN:** Not a certification. **SOC 2** asks for evidence of controls: access control (roles, tenant isolation tests), change management (PR + CI + review), monitoring (logs, correlation ids), vulnerability management (weekly scans, Dependabot, CodeQL, ZAP). **HIPAA** applies if Faro ever stores health data: it would require encryption at rest and in transit, access audit logs, minimum necessary access and agreements with providers; Faro stores none today. Legal validation belongs to the compliance owner.
**ES:** No es una certificación. **SOC 2** pide evidencia de controles: control de acceso (roles, pruebas de aislamiento), gestión de cambios (PR + CI + revisión), monitoreo (logs, ids de correlación), gestión de vulnerabilidades (escaneos semanales, Dependabot, CodeQL, ZAP). **HIPAA** aplicaría si Faro guardara datos de salud: exigiría cifrado en reposo y tránsito, logs de acceso, acceso mínimo necesario y acuerdos con proveedores; hoy no guarda ninguno. La validación legal corresponde al área responsable.
