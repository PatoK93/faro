# SLO and error budget policy / SLO y política de presupuesto de error

Status: current

**EN:** The two SLOs and their alerts come from step 14 ([observability.md](../observability.md), unchanged). Step 22 adds the policy, the budget panels and the arithmetic. Window: 30 days (720 h).
**ES:** Los dos SLO y sus alertas vienen del paso 14 (sin cambios). El paso 22 suma la política, los paneles de presupuesto y la cuenta. Ventana: 30 días (720 h).

| SLO | Objective / Objetivo | Budget / Presupuesto |
|---|---|---|
| SLO-1 availability | 99.5% of bookings requests without 5xx | 0.5% = **3.6 h** of total outage per 30 days, or 0.5% of requests |
| SLO-2 latency | p95 of `POST .../bookings` below 300 ms | the alert fires when both windows are above 300 ms |

## If availability falls / Si baja la disponibilidad

**EN:** Burn rate = error ratio / 0.005. Days to spend the whole budget at a constant availability = 30 / burn rate. The dashboard row "Error budget · SLO-1, 30 days" shows the budget left, the hours left at the current 1h burn and the budget spent.
**ES:** Burn rate = proporción de error / 0,005. Días para gastar todo el presupuesto con disponibilidad constante = 30 / burn rate.

| Availability / Disponibilidad | Burn rate | Budget gone in / Presupuesto agotado en | Alert |
|---|---|---|---|
| 99.5% | 1x | 30 days (exactly the objective) | none |
| 99.0% | 2x | 15 days | none (ticket only if it persists, 6x needed) |
| 97.0% | 6x | 5 days | slow burn: ticket |
| 92.8% | 14.4x | 50 hours | fast burn: **page** |
| 90% | 20x | 36 hours | page |
| 0% (down) | 200x | **3.6 hours** | page |

**EN:** A burn of 14.4x for 1 hour spends 2% of the budget; 6x for 6 hours spends 5%. If availability stays at 99.0% from day 1, on day 15 the budget is zero and the objective is already broken even though no alert ever paged: that is why the slow-burn ticket exists.
**ES:** 14,4x durante 1 hora gasta el 2% del presupuesto; 6x durante 6 horas, el 5%. Con 99,0% sostenido, al día 15 el presupuesto es cero aunque ninguna alerta haya avisado: por eso existe el ticket de quema lenta.

## Policy / Política

| Budget left / Presupuesto restante | What we do / Qué hacemos |
|---|---|
| above 50% | Normal releases. / Releases normales. |
| 25% to 50% | Risky changes (migrations, locking, saga) need a second review and a rollback plan written in the PR. / Cambios riesgosos con segunda revisión y plan de reversa. |
| below 25% | Feature freeze: only reliability fixes and rollbacks until the budget is back above 25%. The CD of a feature is not approved (prod approval is the owner's call). / Congelar features. |
| exhausted (0%) | Freeze as above plus a post-mortem of what spent it; the owner decides when to lift it. / Congelamiento y post-mortem. |
| one incident spent more than 20% | Post-mortem required, blameless ([template](post-mortem-2026-12-17-api-down.md)). / Post-mortem obligatorio. |

**EN:** Not an SLO: planned maintenance on the local cluster, load tests (k6) against a copy, and dependencies that are down in a lab. Both SLOs are on the bookings routes only (what a customer feels first).
**ES:** No cuentan: mantenimiento planificado, pruebas de carga contra una copia y dependencias caídas en un lab.
