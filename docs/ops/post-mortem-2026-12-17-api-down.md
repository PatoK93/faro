# Post-mortem: database down, slow burn paged and fast burn did not / Base caída: avisó la quema lenta y no la rápida

Status: current

Date / Fecha: 2026-12-17. **Simulated incident (game day)** in local Compose (UC-178, step 22): no real users, no real data. Blameless: "someone" below is a role, not a person. / Incidente simulado en Compose local; sin personas reales; sin culpables.

## Summary / Resumen

**EN:** With 10 virtual users creating bookings (about 110 requests per second), the SQL Server container was stopped at 20:27:28 UTC. Every create-booking request failed with 5xx. The alert **SLO-1 slow burn** went to firing at 20:40:03 (12.6 min later); **SLO-1 fast burn, the one that pages, never fired** although the 5 minute burn rate was 200x (a total outage). The runbook step "restart the dependency" ended the incident: `docker start` at 20:42:13, API ready at 20:42:24, 0 failed of 2,274 requests in the next 20 s.
**ES:** Con 10 usuarios virtuales creando reservas se detuvo el contenedor de SQL Server a las 20:27:28. Todo pedido de crear reserva falló con 5xx. La alerta de quema lenta pasó a firing a las 20:40:03 (12,6 min después); la de quema rápida, la que avisa de inmediato, nunca se disparó aunque la quema de 5 min era 200x (caída total). El runbook resolvió: reiniciar la dependencia.

## Impact / Impacto

| | |
|---|---|
| Duration with traffic / Duración con tráfico | 20:27:28 to 20:39:26 (12 min; the load ended there) |
| 5xx in the last hour / 5xx en la última hora | about 118,800 requests |
| Budget SLO-1 | spent about 12 times in the 1 h of data of this stack (see "Why" below); on a real 30-day window the same incident is 12 min of total outage = **5.6% of the 216 min budget at 100% failure** / gastó unas 12 veces con 1 h de datos; en una ventana real de 30 días son 12 min de caída total = 5,6% del presupuesto de 216 min |
| Customers | none (simulated) |

## Timeline (UTC) / Línea de tiempo

| Time | Event / Evento |
|---|---|
| 20:11 to 20:25 | **First attempt (false start)**: the API rate limit (100 per minute by default) answered 429 to almost everything and k6 looped at about 2,400 requests per second. Stopped, API restarted with `RATE_LIMIT_PERMIT=100000` |
| 20:23:26 | Baseline load starts: about 110 req/s, 0 failures, create_booking p95 74 ms |
| 20:27:28 | **Fault**: `docker stop faro-sql-1` |
| 20:35 | Alert SLO-1 slow burn goes to pending |
| 20:39:26 | Load ends (16 min run) |
| 20:40:03 | **SLO-1 slow burn firing** (ticket severity). Fast burn still inactive |
| 20:42:13 | Mitigation, runbook [slo-1-fast-burn](runbooks.md#slo-1-fast-burn) step 3: `docker start faro-sql-1` |
| 20:42:24 | `/health/ready` 200. Verification: 20 s of load, 0 failed of 2,274, p95 74 ms |

## Detection and response / Detección y respuesta

- **Time to detect / Tiempo hasta detectar:** 12.6 min from the fault to the first firing alert (slow burn), and it was the ticket alert, not the page. Target for a total outage: the fast burn must page within about 5 min.
- **Time to mitigate / Tiempo hasta mitigar:** 2 min from firing to the fix. The runbook was enough: no improvisation needed.

## Why the fast burn did not fire / Por qué no se disparó

**EN:** Fast burn needs both windows above 14.4x. The 5 minute burn was 200x, but the **1 hour burn was 7.5x**: the false start put about 1.84 million 429 answers in the same hour, and 429 counts as a good request for the SLO (the client was refused, the service worked). The denominator was diluted 20 to 1. The alert did its job as designed; the design assumed that the traffic of the last hour looks like the traffic of the last 5 minutes. A burst of rejected traffic breaks that assumption.
**ES:** La quema rápida necesita las dos ventanas sobre 14,4x. La de 5 min era 200x, pero la de 1 hora era 7,5x: el falso comienzo dejó 1,84 millones de respuestas 429 en la misma hora y un 429 cuenta como pedido bueno. El denominador quedó diluido 20 a 1.

## What went well / Lo que salió bien

- The runbook and the dashboard led straight to the cause (5xx on one route, `ready` failing on the database, SQL traces and logs).
- The API recovered by itself when SQL came back: no restart, no data lost (the outbox kept the messages).
- The game day found the dilution before a real incident did.

## Action items / Acciones

| # | Action / Acción | Status |
|---|---|---|
| 1 | Runbook updated: check the share of 429 on the route and who is flooding; 429 dilutes the burn rate. / Runbook actualizado. | **Done** ([runbooks.md](runbooks.md)) |
| 2 | Proposal: a symptom alert "API not ready for 2 minutes" (probe of `/health/ready`) that pages regardless of the volume of traffic. Needs the owner's decision (it changes the alert set of step 14). / Propuesta: alerta de síntoma con sonda de `/health/ready`. Decide el dueño. | **Done 2026-12-17** (TD-50): alert `faro-api-failing` (5xx among non-429 requests, 2 and 5 min; no probe, 5xx covers a dead database) |
| 3 | Proposal: count requests refused by the rate limiter (429) apart, so a flood is visible on its own panel. / Propuesta: panel de 429. | **Done 2026-12-17** (TD-50): panel "Requests refused by the rate limiter (429)" |
| 4 | Load tests must raise the rate limit (`RATE_LIMIT_PERMIT`) as the compose file says; written in the runbook. / Las pruebas de carga suben el límite. | **Done** |
