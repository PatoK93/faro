# ADR-039: BFF with cookies stays in the lab, Faro keeps code + PKCE / El BFF con cookies queda en el lab, Faro sigue con código + PKCE

Status: current

Date / Fecha: 2026-12-19 · Gaps step 10 · Debt: TD-80 · Lab: `dotnet-labs/step-10-bff`

**Context / Contexto.** EN: ADR-011 chose authorization code + PKCE in the browser (angular-oauth2-oidc, and the same client in React) with the token in `sessionStorage`, and left the BFF (cookie session, tokens only on the server) "as the next option". Gaps step 10 asks to practise it. Patricio chose: lab plus this ADR, Faro unchanged. **ES:** ADR-011 eligió código + PKCE en el navegador con el token en `sessionStorage` y dejó el BFF como opción; Patricio eligió lab más ADR, Faro sin cambios.

**Decision / Decisión.**
1. **EN:** The BFF is built and tested in `dotnet-labs/step-10-bff` (14 tests): `__Host-` cookie with `HttpOnly`, `Secure`, `SameSite=Strict`; the ticket and tokens in a server-side store; `/bff/user` returns claims only; `/api/*` swaps the cookie for the bearer token; `X-CSRF` header plus `Origin` check; expired token ends the session. **ES:** el BFF se construye y prueba en el lab.
2. **EN:** Faro's two SPAs keep code + PKCE and the token in `sessionStorage`. The XSS exposure stays a documented residual risk (`docs/threat-model.md`) bounded by the strict CSP of step 21 and Angular/React escaping. **ES:** los dos fronts siguen igual; el riesgo de XSS queda documentado y acotado por la CSP estricta.
3. **EN:** If the risk ever has to go down, the BFF is the **YARP gateway** (`src/Faro.Gateway`, ADR-023): it already sits in front of the API, so it would hold the cookie session and add the token; the API keeps validating bearer tokens, so nothing behind the gateway changes. **ES:** si hace falta bajar el riesgo, el BFF es el gateway YARP; la API sigue validando bearer.

**Why not now / Por qué no ahora.** EN: it touches Angular, React (login, silent refresh, logout), the gateway (sessions, a shared store for more than one replica: Redis), Keycloak (a confidential client), the Helm chart and the Playwright suites of both fronts, for a risk the CSP already narrows; session state in the gateway also becomes something to scale and to lose on restart. It is a day or more of work with a wide blast radius, so it waits for a decision that XSS is the top risk (TD-80). **ES:** toca demasiado para un riesgo que la CSP ya reduce, y la sesión en el gateway se vuelve estado a escalar.

**Alternatives discarded / Alternativas descartadas.** EN: (a) BFF in Faro now (Patricio's option 2: not chosen); (b) tokens in memory only with silent refresh via iframe: breaks on reload and third-party cookie rules; (c) Duende BFF package: commercial licence above a revenue threshold; the lab shows the same mechanics with the framework's own cookie and OpenID Connect handlers. **ES:** (a) BFF ya en Faro, no elegido; (b) token solo en memoria; (c) Duende BFF, comercial.

**Not verified / Sin verificar.** EN: the OpenID Connect leg against a real provider and token refresh (see the lab README). **ES:** la parte OpenID Connect contra un proveedor real y el refresh de token.
