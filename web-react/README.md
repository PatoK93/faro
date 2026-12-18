# Faro Web React / Faro Web React

Status: current

**EN:** Second front of Faro (step 23, v0.23): React 19 + TypeScript + Vite + React Router over the same API and the same Keycloak client as the Angular front (`src/Faro.Web`). Same six screens, same labels and test ids. Comparison: `docs/front-angular-vs-react.md`. Decision: `docs/adr/ADR-021-react-second-front.md`.
**ES:** Segundo front de Faro: React 19 + TypeScript + Vite sobre la misma API y el mismo cliente de Keycloak que el front Angular. Mismas seis pantallas, mismos textos e ids de prueba.

| Command / Comando | What / Qué |
|---|---|
| `npm ci` | Install / Instalar |
| `npm run dev` | Dev server on http://localhost:4300 (needs API 5080 and Keycloak 8180 running) / Servidor en 4300 |
| `npm test` | Unit and component tests (Vitest + Testing Library, jsdom) / Pruebas unitarias y de componentes |
| `npm run build` | Type check + production bundle in `dist/` / Chequeo de tipos y bundle |
| `npm run api:gen` | Regenerate the TypeScript client from `../src/Faro.Web/openapi.v1.json` (NSwag `Fetch`) / Regenerar el cliente |
| `npm run e2e` | Playwright (it lives in `../src/Faro.Web`: `playwright.react.config.ts`, so both fronts share one Playwright): Angular specs against React + `e2e-react/react.spec.ts`. Fresh stack: `tools/e2e-containers.sh react` / Playwright vive en `src/Faro.Web` |

| Folder / Carpeta | Content / Contenido |
|---|---|
| `src/api/` | Generated client (do not edit) / Cliente generado |
| `src/core/` | `env` (runtime `/config.json`), `api` (transport: token, 401 renewal, ApiProblem), `auth` (OIDC code + PKCE), `catalog`, `hooks` (`useAsync`), `problem`, `claims` |
| `src/features/` | One folder per screen with its test / Una carpeta por pantalla con su prueba |
| `../src/Faro.Web/e2e-react/` | React-only Playwright specs (login, errors, FE-27) / Specs propios de React |

**EN:** Image: `deploy/docker/WebReact.Dockerfile` (types and tests gate the build; same nginx, headers and CSP as Angular); Compose service `web-react` on port 4300. No Helm or CD yet (TD-57).
**ES:** Imagen con el mismo nginx; servicio `web-react` en Compose, puerto 4300. Sin Helm ni CD todavía.
