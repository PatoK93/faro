# ADR-027: event sourcing only in the lab / Event sourcing solo en el lab

Status: current

**Context / Contexto.** EN: Roadmap step 25 asks for CQRS and event sourcing in depth. ADR-006 decided CQRS level 1 and no event sourcing for Faro. ES: El paso 25 pide CQRS y event sourcing a fondo. El ADR-006 decidió CQRS nivel 1 y sin event sourcing.

**Decision / Decisión.**
1. **EN:** ADR-006 stands. Event sourcing is built in `dotnet-labs/stage4-architecture/event-sourcing` with a mini domain (an account: events, rebuild, snapshot, projection). **ES:** el ADR-006 sigue; event sourcing va al lab.
2. **EN:** Revisit only if Faro needs what event sourcing gives and nothing cheaper does: a legal audit of every change with replay, or temporal queries ("what did the booking look like on Monday?"). The booking status history and the outbox events already cover audit today. **ES:** se revisa solo si hace falta auditoría legal con replay o consultas temporales.

**Not applied from the roadmap / Del roadmap no se aplicó.** EN: nothing: applying it in Faro would replace the aggregate persistence of step 4 for no business reason (premise 20 option c, answered by ADR-006). ES: nada.

**Consequences / Consecuencias.** EN: the lab shows the cost: every read model is a projection, schema changes need upcasting, and "delete my data" fights an append-only log. ES: el lab muestra el costo.
