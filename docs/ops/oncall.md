# On-call / Guardia

Status: current

**EN:** Faro is a one-owner project, so the rotation below is a template the owner applies when the team grows; the roles are real and the first column is what is done today. Roles, not names: a person is never "the cause" of an incident (blameless).
**ES:** Faro tiene un solo dueño: la rotación es una plantilla para cuando crezca el equipo; los roles son reales. Roles, no nombres.

| Item | Rule / Regla |
|---|---|
| Rotation / Rotación | Weekly, handoff Monday 10:00; primary and secondary; nobody is primary two weeks in a row. / Semanal; titular y suplente. |
| Page (severity `page`) | SLO-1 fast burn, SLO-2 latency: acknowledge in 15 min. / Reconocer en 15 min. |
| Ticket (severity `ticket`) | SLO-1 slow burn: handled in business hours, same day. / En horario laboral, el mismo día. |
| Escalation / Escalada | Not acknowledged in 15 min → secondary. Not mitigated in 60 min → owner of the module (Tenants, Bookings, Billing). Customer impact beyond an hour → owner decides on a status note. / Sin reconocer en 15 min → suplente; sin mitigar en 60 → dueño del módulo. |
| Handoff / Traspaso | Written note: open incidents, alerts that flapped, changes in flight, budget left (dashboard), anything fragile. Template below. / Nota escrita. |
| After an incident / Después | Mitigate first, understand later; post-mortem within 5 business days if budget spent was above 20% or a customer noticed. / Mitigar primero. |

## Handoff note template / Plantilla de traspaso

```
Week / Semana:   Primary → next:
Budget left SLO-1 (30d):        Budget left SLO-2:
Open incidents / alerts that flapped:
Changes in flight (PRs, deploys, migrations):
Fragile things / watch list:
Runbooks that were wrong or missing (fix them):
```

**EN:** Alerts are only visible in Grafana (no e-mail or chat, decision of 2026-12-14), so on-call means opening the dashboard at the start of the shift. **ES:** Las alertas solo se ven en Grafana: la guardia empieza abriendo el tablero.
