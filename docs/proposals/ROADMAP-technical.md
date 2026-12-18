# Technical roadmap, next 3 quarters / Hoja de ruta técnica, próximos 3 trimestres

Status: current

**EN:** A technical roadmap says what the platform needs and why, in outcomes, not in tools (step 25, UC-207). Order = risk first, then leverage.
**ES:** Una hoja de ruta técnica dice qué necesita la plataforma y por qué, en resultados y no en herramientas. Orden: primero riesgo, después palanca.

| Quarter / Trimestre | Outcome / Resultado | Why now / Por qué ahora | Evidence it worked / Evidencia |
|---|---|---|---|
| Q1 | Gateway in `kind` and the Helm chart (DONE 2026-12-18, TD-66). / Gateway en kind y en el chart (HECHO). | Done: the real deploy path has it too. / Hecho: el camino real de despliegue también lo tiene. | Same smoke test passes through the gateway in dev and prod. / La misma prueba de humo pasa por el gateway. |
| Q1 | Agent conversations survive a restart (DONE 2026-12-18, TD-67). / Las conversaciones del agente sobreviven a un reinicio (HECHO). | An approval pending during a deploy is lost today. / Una aprobación pendiente en un deploy se pierde. | Restart test with a pending approval. / Prueba de reinicio con aprobación pendiente. |
| Q2 | Jobs for reports and cleanups on Hangfire, with failure alerts. / Trabajos de reportes y limpieza en Hangfire, con alertas. | The sweeper proved the pattern. / El barredor probó el patrón. | Alert fires on a forced failure. / La alerta salta con una falla provocada. |
| Q2 | Decide per-tenant database for premium plans (ADR-028). / Decidir base por tenant para planes premium. | First contract asking for data residency. / Primer contrato que pida residencia de datos. | ADR with cost per tenant from the finops report. / ADR con costo por tenant. |
| Q3 | Review against Well-Architected again; close or accept every finding. / Revisión contra Well-Architected de nuevo. | Findings in `stage4-architecture/well-architected` are dated 2026-12. / Los hallazgos son de 2026-12. | Findings table with owner and date. / Tabla de hallazgos con dueño y fecha. |
