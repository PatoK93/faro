# ADR-023: YARP gateway and Polly resilience / Gateway con YARP y resiliencia con Polly

Status: current

**Context / Contexto.** EN: Roadmap step 25 asks for API Management (or YARP "if you do not want to spend") in front of the API, and resilience with Polly. Faro already had Polly through `AddStandardResilienceHandler` on the HTTP clients (ADR-010). ES: El paso 25 pide API Management (o YARP si no querés gastar) delante de la API y resiliencia con Polly. Faro ya tenía Polly en los clientes HTTP (ADR-010).

**Decision / Decisión.**
1. **EN:** `src/Faro.Gateway` with YARP 2.3 is the single door for `/api`, `/mcp` and the operational endpoints (`/health`, `/version`, `/openapi`). It routes and protects; it does not authenticate and never reads or changes the tenant (BR-60, BR-61 stay in the API). **ES:** Puerta única con YARP; enruta y protege, no autentica ni toca el tenant.
2. **EN:** Azure API Management is not used: Patricio's order of 2026-12-13 (premise 17) forbids Azure and APIM has no free tier worth the setup. YARP gives routing, timeouts, health checks and transforms; the parts of APIM that YARP does not cover (developer portal, subscriptions, policies as XML) are a concept, not code. **ES:** Sin APIM (premisa 17).
3. **EN:** The gateway takes the port the fronts already use (5080 in Compose); the API moves behind it (5081 direct, for debugging). No front, CSP or test changes. **ES:** El gateway toma el 5080; la API queda detrás (5081 directo).
4. **EN:** Polly v8 at two new points: a circuit breaker in the gateway (`UpstreamBreakerMiddleware`, opens after 5 failures out of 5 calls in 10 s, 15 s break, 503 `urn:faro:problem:upstream-unavailable` with `Retry-After`) and a timeout plus circuit breaker around the Redis availability cache (300 ms per call, opens after 3 calls with half failing, 15 s break) so a dead Redis is skipped at once. Timeouts of the proxied call are YARP's (route `Timeout`, cluster `ActivityTimeout`). Retries stay out of the gateway: a `POST` is not safe to repeat blindly (the API already has idempotency keys). **ES:** Polly v8 en dos puntos nuevos.
5. **EN:** Trusting `X-Forwarded-For` in the API is opt-in (`Gateway:TrustForwardedHeaders`), on only where the gateway is the one door; otherwise the per-IP limit of anonymous callers would count the gateway. **ES:** Confiar en X-Forwarded-For es opcional.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: API Management, Functions, Logic Apps and Event Grid are written about but not deployed (Azure is out, premise 17); `docs/azure-vs-aws.md` and the lab review cover the concepts. .NET Aspire service defaults are not used in the services: Faro already has its own telemetry setup (`Faro.Observability`). ES: APIM, Functions, Logic Apps y Event Grid no se despliegan (Azure fuera).

**Consequences / Consecuencias.** EN: one more hop (a few ms) and one more process to run; the chart and kind do not have the gateway yet (TD-66). The breaker is one per gateway process, not per route, because there is one cluster. ES: un salto más y un proceso más; el chart, kind y el pipeline lo llevan desde el cierre del paso 25 (TD-66).
