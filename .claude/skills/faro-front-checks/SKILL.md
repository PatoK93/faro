---
name: faro-front-checks
description: Run Faro's two front checks (Angular and React) locally - types, unit and component tests, generated clients up to date, and the end-to-end run of each front on a fresh container stack. Use before closing any change that touches src/Faro.Web, web-react/, the OpenAPI contract, the API or the nginx image. / Correr los controles de los dos fronts (Angular y React) en local.
---

# Faro front checks / Controles de los fronts

Rule (premise 12): a screen change lands in BOTH fronts, with the same labels and `data-testid`s, because the Angular e2e specs also run against React. / Un cambio de pantalla va en AMBOS fronts.

1. **Clients up to date / Clientes al día:** `cd src/Faro.Web && npm run api:gen` and `cd web-react && npm run api:gen`; `git diff --exit-code` on both `api/` folders. A contract change regenerates two clients.
2. **Angular:** `cd src/Faro.Web && npx ng test --watch=false` (77 tests) and `npx ng build`.
3. **React:** `cd web-react && npm test && npm run build` (types, 69 tests, bundle). The browser telemetry (FE-35) has its own tests, same as Angular's.
4. **End to end, one fresh stack per front** (both fronts book the same slots): `bash tools/e2e-containers.sh angular` then `bash tools/e2e-containers.sh react` (needs Docker and `deploy/compose/.env` or random secrets; it brings the stack down at the end, premise 19). React run = the Angular booking, a11y and assistant specs against `http://localhost:4300` + `src/Faro.Web/e2e-react/react.spec.ts` (login, errors, FE-27).
5. `web-vitals.spec.ts` (NFR-128) runs in both e2e runs: LCP, CLS and an INP proxy per screen against the web.dev "good" budget; it reports the numbers in the test annotations. / Corre en las dos corridas e2e.
6. A failure in only one front is a real difference between them: fix the front, never the shared spec. / Si falla solo en un front es una diferencia real.
