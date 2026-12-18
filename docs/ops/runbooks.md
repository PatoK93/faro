# Runbooks / Runbooks

Status: current

**EN:** One per alert (the alert annotation `runbook` links here). Same shape: what it means, check, mitigate, escalate. Generic flow: [observability.md](../observability.md#alerts-and-the-postmortem-flow).
**ES:** Uno por alerta. Misma forma: qué significa, verificar, mitigar, escalar.

## slo-1-fast-burn

**EN:** *Page.* The bookings API returns 5xx at more than 14.4x the budget, in 5 min and 1 h: roughly 7% or more of requests fail. At this rate the budget is gone in about 2 days; if everything fails, in 3.6 h.
**ES:** *Aviso inmediato.* La API de reservas devuelve 5xx a más de 14,4x del presupuesto.

1. **Check / Verificar.** Dashboard "Faro · overview and SLOs": which route, since when; "Errors (5xx) per second". Is `/health/ready` ok? `docker compose -f deploy/compose/compose.yaml ps` (or `kubectl -n <ns> get pods`).
2. **Volume first.** Look at the share of status 429 on the route: a client flooding the rate limiter makes the 1 h window look healthy (429 counts as good) while the 5 min window burns; it hid a total outage in the game day ([post-mortem](post-mortem-2026-12-17-api-down.md)). Load tests must raise `RATE_LIMIT_PERMIT`.
2b. **Where.** One dependency down is the usual cause: SQL, Redis, Service Bus. `ready` names the failing check. A 5xx on one route only means code: look at the traces (TraceQL `{ resource.service.name = "faro-api" && status = error }`) and the log panel.
3. **Mitigate / Mitigar.** Dependency down: restart it (`docker compose restart <svc>` or `kubectl rollout restart`); the API recovers by itself (retries, health checks). Started right after a deploy: roll back (`tools/delivery/rollback.ps1 -Env <env>`, or revert the Git commit when Argo CD manages it). Do not debug in production before the bleeding stops.
4. **Confirm / Confirmar.** 5xx at zero for 10 min and the alert back to Normal. Write down times (start, detection, mitigation, end).
5. **Escalate / Escalar.** Not mitigated in 60 min → owner of the module. Budget below 25% → freeze ([policy](slo-error-budget.md)).

## api-failing

**EN:** *Page (symptom).* More than half of the non-429 booking requests answer 5xx in 2 min and 5 min, whatever the traffic volume. It fires on a total outage even when a flood of 429 answers hides it from the burn-rate alert (game day, TD-50).
**ES:** *Aviso inmediato (síntoma).* Más de la mitad de los pedidos de reservas que no son 429 devuelven 5xx en 2 y 5 min, sin importar el volumen; avisa aunque un diluvio de 429 oculte la caída a la quema.

1. **Check / Verificar.** Same as [slo-1-fast-burn](#slo-1-fast-burn) step 1 and 2b: `/health/ready` names the failing dependency; the dashboard panel "Requests refused by the rate limiter (429)" shows a flood.
2. **Mitigate / Mitigar.** As in slo-1-fast-burn step 3. If a flood is the cause of the outage, find who sends it and raise or fix the limit.
3. **Confirm / Confirmar.** 5xx at zero for 10 min and the alert back to Normal. If the pod is gone and no data arrives, the alert stays Normal (noDataState OK): check the pods by hand.

## job-failed

**EN:** *Ticket (TD-68).* A Hangfire background job (today: `OverdueSweepJob`, the sweep of overdue pending bookings, BR-09) failed after its last retry. Nobody is woken up, but expired bookings keep holding their slot until it runs again.
**ES:** *Ticket (TD-68).* Un trabajo de Hangfire (hoy `OverdueSweepJob`, el barrido de reservas pendientes vencidas, BR-09) falló tras su último reintento. Nadie se despierta, pero las reservas vencidas siguen ocupando su horario hasta que corra de nuevo.

1. **Check / Verificar.** The dashboard panel "Background jobs failed for good" names the job. The API logs of that minute carry the exception (`Hangfire.Server` category). With `Jobs__Dashboard=true` and a platform-admin token, `/hangfire` shows the failed job and its stack.
2. **Mitigate / Mitigar.** The recurring job keeps running every minute, so a transient cause (database restart) heals by itself: check that the next run succeeds. A permanent cause (bad data, a bug) needs a fix and a deploy; meanwhile `/hangfire` lets a platform admin retry the failed run by hand.
3. **Confirm / Confirmar.** No new `faro_jobs_failed_total` increase for 15 min and the alert back to Normal.

## slo-1-slow-burn

**EN:** *Ticket.* Errors at more than 6x the budget during 30 min and 6 h: a low steady failure rate. Nobody is woken up, but the budget runs out in about 5 days.
**ES:** *Ticket.* Errores sostenidos y bajos; el presupuesto se agota en unos 5 días.

1. **Check.** Which route and which status code (`500` vs `503`); compare with the last deploy time in the dashboard and in `git log`.
2. **Causes seen so far / Causas típicas.** A rare path with an unhandled case (look at the logs by trace id), timeouts to a slow dependency, a pod restarting every few minutes (`kubectl get pods`, restarts).
3. **Mitigate.** Fix forward with a test, or roll back if it started with a release. Open the issue with the evidence (query, trace id).
4. **Close.** The 6 h window needs hours to clear; confirm with the 30 min panel, not with the alert.

## slo-2-latency

**EN:** *Page.* p95 of `POST .../bookings` above 300 ms in 5 min and 1 h. Slow, not broken (SLO-1 usually quiet). Worked example with traces and SQL: [post-mortem of step 14](../postmortems/2026-12-14-missing-member-index.md).
**ES:** *Aviso.* Lento, no roto.

1. **Check.** Panel "Duration p50 / p95 / p99": step change or slope? Step: a change (deploy, index, config). Slope: growth in data or load.
2. **Traces.** "Slowest traces" panel; the longest span is the culprit (SQL `UPDLOCK` waits mean another transaction holds the space row; a missing index shows as slow reads after the span).
3. **Measure before fixing.** `SET STATISTICS IO, TIME ON` in SQL; compare with the baseline (k6 `perf/booking.js`).
4. **Mitigate.** Roll back the change, restore the index, or scale the API (`kubectl scale`, HPA) if CPU is the limit. 
5. **After.** Re-run the same k6 and keep the number in the post-mortem.
