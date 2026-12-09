# ADR-001: Angular front, generated client, CORS and tests / Front Angular, cliente generado, CORS y pruebas

Status: current

Date / Fecha: 2026-12-09 · Step / Paso: 5B (v0.5.1)

## Context / Contexto

**EN:** Step 5B asks for a front end for the four screens of the spec (UC-20 to UC-23) that consumes the API of step 5, with a typed client generated from OpenAPI, Problem Details errors on screen and an end-to-end test of the booking flow.
**ES:** El paso 5B pide un front para las cuatro pantallas de la spec (UC-20 a UC-23) que consuma la API del paso 5, con un cliente tipado generado desde OpenAPI, errores Problem Details en pantalla y una prueba de punta a punta del flujo de reserva.

## Decisions / Decisiones

| # | Decision / Decisión | Why / Por qué | Discarded / Descartado |
|---|---|---|---|
| 1 | Angular 22 with TypeScript 6.0, strict, standalone components, signals, Signal Forms, lazy routes. Folder `src/Faro.Web`. / Angular 22 con TypeScript 6.0, estricto, componentes standalone, signals, Signal Forms, rutas diferidas. Carpeta `src/Faro.Web`. | Latest Angular (22.3). TypeScript 7 is out, but Angular 22 pins `~6.0`; use the newest TypeScript the framework supports. / Última versión de Angular (22.3). TypeScript 7 existe, pero Angular 22 exige `~6.0`: se usa el más nuevo que el framework soporta. | React (roadmap reason: the market asks Angular + .NET). |
| 2 | Client generated with **NSwag** (`nswag.json`, `npm run api:gen`), committed in `src/app/api/faro-api.generated.ts`. / Cliente generado con **NSwag**, commiteado. | It emits services on `HttpClient`, so the interceptors (token, errors) apply to every call. CI regenerates it and fails on any diff, so the front cannot drift from the API. / Emite servicios sobre `HttpClient`: los interceptores aplican a cada llamada. El CI lo regenera y falla si hay diferencias: el front no se separa de la API. | Kiota (own fetch adapter, bypasses Angular interceptors), openapi-typescript (types only). Approved by Patricio 2026-12-09. |
| 3 | The API shapes its OpenAPI document (`OpenApiTransformers`): fixed `/api/v1/` paths, plain numbers, `Idempotency-Key` as a declared header, `ProblemDetails` on 400/404/409/422. / La API ajusta su documento OpenAPI: rutas `/api/v1/` fijas, números simples, `Idempotency-Key` declarada, `ProblemDetails` en 400/404/409/422. | The default document had `/api/v{version}/` paths, `integer\|string` numbers and no error shape: the generated client would be wrong. / El documento por defecto tenía rutas `/api/v{version}/`, números `integer\|string` y sin forma de error: el cliente generado habría salido mal. | Fixing it in the generator config (the contract would stay wrong for other consumers). |
| 4 | CORS in the API (`Cors:AllowedOrigins`) and the API URL in Angular environment files. No dev proxy. / CORS en la API y la URL de la API en archivos de entorno de Angular. Sin proxy de dev. | Static Web Apps Free has no proxy to an own API (step 12). The browser, not the server, enforces CORS (Postman does not). Approved by Patricio 2026-12-09. / Static Web Apps Free no tiene proxy a una API propia (paso 12). El navegador, no el servidor, aplica CORS (Postman no). | Dev-only proxy (breaks at deploy). |
| 5 | Dev UI for the API: **Scalar** at `/scalar` (Development only) reading `/openapi/v1.json`. / UI de desarrollo para la API: **Scalar** en `/scalar` (solo Development). | .NET 10 ships the OpenAPI document but no UI (Swagger UI left the templates). `dotnet run --project src/Faro.Api` opens it on http://localhost:5080. / .NET 10 trae el documento OpenAPI pero no UI. | Swagger UI (Swashbuckle) |
| 6 | Synthetic seed `DevSeeder`, only when `Seed:Enabled` (on in `appsettings.Development.json`): tenant "Nido Cowork" with fixed ids, 4 spaces, 1 member. The front reads the tenant and member ids from the environment until login (step 10). / Semilla sintética solo si `Seed:Enabled`: tenant con ids fijos, 4 espacios, 1 miembro. El front lee los ids del entorno hasta el login (paso 10). | The API has no "list tenants" and ids are random GUIDs (BR-41); the seed gives the front and the e2e tests something stable to point at. / La API no lista tenants y los ids son GUID aleatorios (BR-41); la semilla da algo estable. | Creating data from the front. |
| 7 | Tests: Vitest (Angular unit builder) with the real generated client and real interceptors over a fake network; Playwright end-to-end against the real API; axe-core (WCAG A/AA) in Playwright; xUnit tests for CORS, seed and OpenAPI. / Tests: Vitest con el cliente generado y los interceptores reales sobre una red falsa; Playwright de punta a punta contra la API real; axe-core en Playwright; xUnit para CORS, semilla y OpenAPI. | Each layer catches something the others cannot: e.g. unit tests found that the generated client returns error bodies as `Blob`; e2e found that the API refuses availability without `spaceId` or `type`. / Cada capa atrapa lo que las otras no: los unitarios detectaron que el cliente devuelve errores como `Blob`; el e2e, que la API rechaza disponibilidad sin `spaceId` ni `type`. | |

## Consequences / Consecuencias

- **EN:** Playwright's runner does not find tests on Node 26 (v26.13.1, checked with Playwright 1.65.2 and 1.66 alpha: even a one-line spec). CI uses Node 24 LTS; locally use `npm run e2e:node24`. Revisit when Playwright supports Node 26.
- **ES:** El runner de Playwright no encuentra tests en Node 26 (v26.13.1, probado con Playwright 1.65.2 y 1.66 alpha: ni un spec de una línea). El CI usa Node 24 LTS; en local usar `npm run e2e:node24`. Revisar cuando Playwright soporte Node 26.
- **EN:** Until login (step 10) `tenantId`/`memberId` are fixed in `src/environments`; the auth interceptor already sends a Bearer token when `AuthToken` has one.
- **ES:** Hasta el login (paso 10) `tenantId`/`memberId` son fijos en `src/environments`; el interceptor ya envía el Bearer cuando `AuthToken` tiene token.
- **EN:** `environment.ts` (production) still points to `http://localhost:5080`; step 12 sets the deployed API URL.
- **ES:** `environment.ts` (producción) todavía apunta a `http://localhost:5080`; el paso 12 pone la URL de la API desplegada.
