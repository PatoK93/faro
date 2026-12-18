# ADR-028: multi-tenant isolation, three models / Aislamiento multi-tenant, tres modelos

Status: current

**Context / Contexto.** EN: Roadmap step 25 asks for multi-tenant isolation at the advanced level. Faro uses one SQL Server database with a `TenantId` on every row and an EF global filter set from the token (BR-60, BR-61, UC-31). ES: El paso 25 pide aislamiento multi-tenant avanzado. Faro usa una base con `TenantId` en cada fila y un filtro global de EF desde el token.

**Decision / Decisión.**
1. **EN:** Shared database and schema + filter (Faro today): cheapest, one migration for all, easy cross-tenant reports; the risk is a missed filter, covered by the global filter, the tenant in every Redis key (UC-31) and the isolation tests. **ES:** base compartida con filtro (hoy).
2. **EN:** Schema per tenant: stronger boundary and per-tenant restore, but migrations run N times and EF model caching needs a key per schema. **ES:** un esquema por tenant.
3. **EN:** Database per tenant: the strongest isolation, per-tenant encryption keys, backups and noisy-neighbour control; the cost is operations (N connections, N migrations, pool pressure) and price. **ES:** una base por tenant.
4. **EN:** Faro keeps model 1. Move a tenant to model 3 only on a contract that demands it (data residency, own keys, a regulator) as a premium plan; `ITenantsDb` and the `UseTenant` call are the seam where the connection would be chosen. **ES:** Faro se queda con el modelo 1.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: nothing is built; this is a decision and a comparison (premise 20 option c: the change would replace working code and Patricio decides when a contract asks for it). ES: no se construye nada.

**Consequences / Consecuencias.** EN: the "cost of being wrong" is a cross-tenant leak: the answer stays in tests (TenantIsolationAndCacheTests, the 17 attack checks of step 21), not in a bigger design. ES: el costo de equivocarse es una fuga entre tenants; se cubre con tests.
