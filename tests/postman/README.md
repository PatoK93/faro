# tests/postman: API smoke with Postman / Newman

Status: current

**EN:** Postman collection for the API (UC-165), run headless with Newman (free, in a container). The TypeScript and .NET Playwright suites cover the same API from code; this one is for people who think in Postman. CI runs it through `e2e/newman.spec.ts` (`FARO_E2E_NEWMAN=1`).
**ES:** Colección de Postman de la API, corrida sin interfaz con Newman (gratis, en contenedor). CI la corre con `e2e/newman.spec.ts`.

```
docker run --rm --network host -v "${PWD}/tests/postman:/etc/newman" postman/newman run faro.postman_collection.json --env-var api=http://localhost:5080 --env-var kc=http://localhost:8180 --env-var password=<DEMO_PASSWORD>
```
