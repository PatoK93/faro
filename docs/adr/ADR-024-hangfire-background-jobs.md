# ADR-024: Hangfire for scheduled work / Hangfire para tareas programadas

Status: current

**Context / Contexto.** EN: `PendingBookingSweeper` was a `BackgroundService` with a `PeriodicTimer`: no retries, no history, no visibility, and two API instances would both sweep. Roadmap step 25 asks for Hangfire or Quartz. ES: El barredor era un `BackgroundService`: sin reintentos, sin historial ni visibilidad, y dos instancias barrerían a la vez.

**Decision / Decisión.**
1. **EN (Patricio, 2026-12-18):** Hangfire 1.8.25 over the Faro SQL Server database, schema `hangfire` (created on first start). Quartz was the alternative: better cron, no dashboard, nothing the outbox does not already do. **ES:** Hangfire sobre SQL Server, esquema `hangfire`.
2. **EN (Patricio):** the sweeper moves to Hangfire as the recurring job `OverdueSweepJob` (BR-09 expiry, BR-11 no-show; rules unchanged). `PendingBookingSweeper` stays as legacy: `[Obsolete]` + `DEPRECATED(25 → Hangfire)`, no longer registered. **ES:** el barredor pasa a Hangfire; queda como legado.
3. **EN:** `[DisableConcurrentExecution]` (SQL lock) so two instances never sweep together, `[AutomaticRetry(3)]`, idempotent by construction (a second run finds nothing). **ES:** sin ejecución concurrente, 3 reintentos, idempotente.
4. **EN:** Cron `* * * * *` by default (`Jobs:SweepCron`): Hangfire's smallest step is one minute, enough for a 15-minute expiry; it replaces `Expiration:SweepSeconds` (30 s). The dashboard `/hangfire` is off by default (`Jobs:Dashboard`) and, when on, only platform admins pass; a browser cannot send a bearer token, so it is for use behind the gateway with a proxy that adds it. **ES:** cron de un minuto; tablero apagado por defecto.
5. **EN:** Tests do not start the Hangfire server: they call the job directly with the fake clock (`ApiFactory.SweepNowAsync`); two tests start Hangfire for real (recurring job registered, dashboard closed to non-admins). Hangfire timing uses real time, not `TimeProvider`: the business rules inside still use the fake clock. **ES:** los tests llaman al trabajo directo.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: Quartz (not chosen). Hangfire Pro, batches and continuations are not needed. ES: Quartz no se eligió.

**Consequences / Consecuencias.** EN: `Newtonsoft.Json` is pinned in `Directory.Packages.props` because Hangfire.Core asks for 11.0.1 (GHSA-5crp-9r3c-p9vr). Hangfire creates its own tables outside EF migrations. The Helm chart gets no change: the job runs inside the API. ES: pin de Newtonsoft.Json; tablas propias fuera de las migraciones de EF.
