# ADR-025: Aspire only for local development / Aspire solo para desarrollo local

Status: current

**Context / Contexto.** EN: Roadmap step 25 lists .NET Aspire (now just "Aspire", aspire.dev). Faro already deploys with Compose, Helm, kind and Argo CD. ES: El paso 25 lista Aspire. Faro ya se despliega con Compose, Helm, kind y Argo CD.

**Decision / Decisión.**
1. **EN (Patricio, 2026-12-18):** `src/Faro.AppHost` is for development only: SQL Server, Redis, API, gateway and agent with the Aspire dashboard (logs, traces, metrics). It replaces nothing. Run it with `dotnet run --project src/Faro.AppHost`. **ES:** solo desarrollo; no reemplaza nada.
2. **EN:** Aspire 17.0.2 as of 2026-12-18. `Aspire.AppHost.Sdk` is obsolete (warning ASPIRE012) and `AddProject<T>` too: the host uses `Microsoft.NET.Sdk`, `Aspire.Hosting.AppHost` and `AddDotnetProject(name, path)`. **ES:** versión actual, sin API obsoleta.
3. **EN:** Redis is a plain container (`AddContainer`), not `Aspire.Hosting.Redis`, which needs a newer StackExchange.Redis than the API (2.13 vs 2.8.58); a dev host does not justify changing the API's library. **ES:** Redis como contenedor simple.
4. **EN:** No Service Bus emulator in the host, so `Messaging:Transport=InMemory` and no Billing: the payment saga is Compose's job. **ES:** sin emulador de Service Bus ni Facturación.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: Aspire manifests and `aspire publish` to Compose/Kubernetes (it would collide with Helm and GitOps, premise 20 option c, and Patricio chose development only); Aspire service defaults in each service (Faro has its own telemetry). ES: no se publican manifiestos desde Aspire.

**Consequences / Consecuencias.** EN: the AppHost compiles in CI (NFR-110) but is not run there: it needs Docker and a dashboard. ES: compila en CI pero no corre ahí.
