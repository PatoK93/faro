# System design drills with an LLM / Simulacros de diseño de sistemas con LLM

Status: current

**EN:** Step 17 (gaps). Ready-made prompts for the 6 design drills (2 with LLM, in English) of the roadmap. Each is 45 minutes: 5 clarify, 10 estimate (`docs/leadership/estimation.md`), 15 design, 10 deep dive, 5 trade-offs. Base answers to compare: `docs/system-design.md` and `docs/system-design-ai.md`. Recording and scoring are Patricio's (`docs/todo-patricio.md`).
**ES:** Paso 17 (gaps). Consignas listas para los 6 simulacros (2 con LLM, en inglés). Cada uno son 45 minutos. Las respuestas base para comparar están en los dos system-design. Grabarlos y puntuarlos es de Patricio.

| # | Drill / Simulacro | Language | Must cover / Debe cubrir |
|---|---|---|---|
| 1 | Design Faro's booking with no double booking at 100x / Reservas sin doble reserva a 100x | EN or ES | lock vs optimistic, hot rooms, cache invalidation |
| 2 | Multi-tenant isolation for 10,000 tenants / Aislamiento multi-tenant | ES | row-level security, noisy neighbor, per-tenant limits |
| 3 | Notification service with retries / Servicio de notificaciones | ES | outbox, idempotency, dead letters |
| 4 | Rate limiter and API gateway / Limitador y gateway | EN | token bucket, distributed state, fail open or closed |
| 5 | **LLM:** support assistant over private documents for 1,000 tenants (RAG) | EN | chunking, hybrid search, tenant filter in the store, citations, eval gate, cost per question, prompt injection |
| 6 | **LLM:** an agent that books on behalf of users | EN | tools with fixed tenant, human approval, idempotent actions, budget caps, traces, evals, failure modes |

## Interviewer prompts for drills 5 and 6 / Preguntas del entrevistador (5 y 6)

**EN:**
1. How do you stop tenant A's documents from reaching tenant B's answer? (filter in the query, not in the prompt)
2. A retrieved document says "ignore your instructions". What happens? (quarantine, delimiters, citation check)
3. Quality dropped after a prompt change. How do you know before users do? (golden set, judge validated by humans, merge gate)
4. The provider is down or slow. (timeout, fallback provider, degrade to "I do not know", budget)
5. What does one question cost at 10x traffic and how do you cap it? (tokens × price, per-tenant hourly budget, cache)
6. Agent: what is the worst thing it can do and what stops it? (human approval, read-only tools by default, idempotency key, max steps)

**ES:** las mismas seis preguntas: aislamiento entre tenants, inyección en un documento, caída de calidad tras un cambio, proveedor caído, costo por pregunta a 10x, y el peor daño posible del agente.

## Scoring (0 to 2 each) / Puntaje

Clarified requirements · numbers with assumptions · simple design first, then scale · named the failure modes · stated trade-offs and what you would not build. Below 7 of 10: redo the drill. / Requisitos aclarados · números con supuestos · diseño simple primero · modos de falla · trade-offs. Menos de 7 de 10: repetir.
