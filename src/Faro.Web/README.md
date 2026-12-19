# Faro.Web: Angular front / Front Angular

Status: current

**EN:** Angular 22 + TypeScript 6 (strict). Four screens: spaces (UC-20), availability (UC-21), new booking (UC-22), my bookings (UC-23). Decisions: `docs/adr/ADR-001-angular-front.md`. Angular rules for AI: `CLAUDE.md` here; Angular CLI MCP in `.mcp.json`.
**ES:** Angular 22 + TypeScript 6 (estricto). Cuatro pantallas: espacios, disponibilidad, nueva reserva y mis reservas. Decisiones en el ADR-001. Reglas de Angular para la IA en `CLAUDE.md`; Angular CLI MCP en `.mcp.json`.

## Login (step 10)

**EN:** Every screen needs a login through Keycloak (code + PKCE, `angular-oauth2-oidc`). Start Keycloak first (`tools/keycloak`, see root README). Users: ana (Member), olga (Operator), tomas (TenantAdmin). e2e logs in by the real login page (`e2e/auth.ts`).
**ES:** Toda pantalla exige login por Keycloak. Levantar Keycloak primero. El e2e entra por la página de login real.

## Run / Correr

```powershell
dotnet run --project ../Faro.Api   # API + seed + Scalar: http://localhost:5080/scalar
npm install
npm start                          # http://localhost:4200
```

## Test / Probar

| Command / Comando | What / Qué |
|---|---|
| `npm test -- --watch=false` | Unit and component tests (Vitest): real generated client and interceptors over a fake network. / Unitarios y de componentes. |
| `npm run e2e:headed` / `npm run e2e:ui` | Same tests with a visible browser, or Playwright's interactive panel. Needs `npx -y node@24 node_modules/@playwright/test/cli.js install chromium` once per PC (full Chromium, not only the headless one). Reuses a back or front already running on 5080 / 4200. / Con navegador visible o panel interactivo; instalar Chromium una vez por PC. |
| `npm run e2e:node24` | Playwright end to end (starts the API and `ng serve` itself): flows, API errors, CORS, OpenAPI and axe accessibility. On Node 24 LTS (CI uses `npm run e2e`). Playwright 1.66.1 runs a probe test on Node 26; full suite unchecked (TD-75). / Punta a punta. |
| `npm run build` | Production build (budgets enforced). / Build de producción. |
| `npm run api:gen` | Regenerate `src/app/api/faro-api.generated.ts` from `openapi.v1.json` (NSwag, `dotnet tool restore` first). / Regenerar el cliente. |
| `npm run format` | Prettier. |

**EN:** After changing the API contract: `curl http://localhost:5080/openapi/v1.json -o openapi.v1.json`, then `npm run api:gen`. CI fails if the generated client is out of date.
**ES:** Tras cambiar el contrato de la API: bajar `openapi.v1.json` de nuevo y correr `npm run api:gen`. El CI falla si el cliente generado está desactualizado.

## Layout / Estructura

```
src/app/api/        generated client (do not edit / no editar)
src/app/core/       Session, AuthToken, interceptors (token, Problem Details), Catalog
src/app/shared/     formatting pipes (zone-aware), problem alert
src/app/features/   spaces, availability, booking, bookings (lazy routes)
src/environments/   API URL and ids per environment
e2e/                Playwright
```

## Traceability / Trazabilidad (spec v0.5.1)

| Requirement / Requisito | Tests |
|---|---|
| UC-20 to UC-23 / NFR-12 | `e2e/booking-flow.spec.ts` (all four screens, full flow) |
| FE-01 errors / errores | `core/api-problem.spec.ts`, `core/interceptors.spec.ts`, `spaces.page.spec.ts`; e2e "slot is taken", "API down" |
| FE-02 time zone / zona horaria | `shared/format.spec.ts`; e2e "FE-02: time zone" (browser in Tokyo) |
| FE-03 price breakdown / desglose | `new-booking.page.spec.ts`; e2e full flow |
| FE-04 Idempotency-Key | `new-booking.page.spec.ts` |
| FE-05 client validation / validación | `availability.page.spec.ts`, `new-booking.page.spec.ts`; e2e availability |
| FE-06 refund and reason / reembolso y motivo | `my-bookings.page.spec.ts`; e2e full flow |
| FE-07 environment, token / entorno, token | `core/interceptors.spec.ts` |
| NFR-09 accessibility / accesibilidad | `e2e/a11y.spec.ts` (empty pages and states with data / páginas y estados con datos) |
| NFR-10 bundle size / peso | `angular.json` budgets (`npm run build` fails above 1 MB) |
| NFR-11 contract / contrato | CI `api:gen` diff; `FrontIntegrationTests.Front_openapi_snapshot_matches_the_api_contract` (.NET) |

