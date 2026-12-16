# Faro system design / Diseño de sistema de Faro

Status: current

Step 17 (no code change). Spec: UC-150, UC-153 (script and section 8). Companions: `docs/architecture.md` (C4, saga), `docs/rfc/RFC-001-billing-real-psp.md`, `docs/system-design-ai.md`. / Paso 17 (sin cambios de código). Complementos: ver arriba.

**EN:** Faro is fictional with synthetic data. The load numbers below are **assumptions** chosen to practice the reasoning, not measurements; the only measured values are the ones cited from other docs. Each number shows how it was derived so it can be redone.
**ES:** Faro es ficticio y con datos sintéticos. Las cargas de abajo son **supuestos** para practicar el razonamiento, no mediciones; lo único medido viene citado de otros docs. Cada número muestra su cálculo.

## 1. Requirements / Requisitos

| Functional / Funcional | Non-functional / No funcional (spec) |
|---|---|
| Browse catalog and availability per tenant (BR-61) / Ver catálogo y disponibilidad | Availability p95 < 300 ms, 99.5 % (NFR-01, NFR-07) |
| Book without double booking (BR-10) / Reservar sin doble reserva | Strong consistency for bookings; cache stale up to 30 s, never to confirm (NFR-02) |
| Pay and invoice by saga (BR-53) / Pagar y facturar | No lost message, no double effect (NFR-05) |
| Notify, assistant with RAG / Notificar, asistente | No tenant sees another's data (NFR-13) |

Out of scope / Fuera de alcance: real payments (RFC-001), multi-region, mobile apps.

## 2. Load estimate / Estimación de carga

Assumptions (1x) / Supuestos: 100 tenants, 50,000 members, **5,000 bookings/day**, 20 availability reads per booking, active window 9 h, peak = 5x average.

| | 1x | 10x | 100x |
|---|---|---|---|
| Bookings/day | 5,000 | 50,000 | 500,000 |
| Booking writes/s at peak | 5,000 / 32,400 s × 5 ≈ **0.8** | 7.7 | **77** |
| Availability reads/s at peak (20x) | **15** | 154 | **1,540** |
| Reads reaching SQL at 95 % cache hit | 0.8 | 7.7 | **77** |
| Rows/year (~300 B each) | 1.8 M ≈ 0.55 GB | 18 M ≈ 5.5 GB | 180 M ≈ 55 GB |
| Messages/s at peak (about 6 per booking: command, reply, 4 events) | 5 | 46 | **460** |

**EN:** Reading: a single SQL Server and one API instance hold 1x and 10x with margin. At 100x the writes are still modest (77/s); what breaks first is **contention on hot spaces** (many people booking the same room at the same time, ADR-002) and the **payment provider's rate limit**, not raw throughput.
**ES:** Lectura: una sola SQL Server y una instancia de API aguantan 1x y 10x. A 100x las escrituras siguen siendo modestas; lo primero que se rompe es la **contención en espacios populares** y el **límite de tasa del proveedor de pagos**, no el rendimiento bruto.

## 3. Pieces and why / Piezas y por qué

| Piece / Pieza | In Faro | Trade-off defended / Trade-off defendido |
|---|---|---|
| Load balancer / Balanceador | Ingress (kind/Helm), stateless API | Sticky sessions avoided: the token carries tenant and role (ADR-011). |
| Cache / Caché | Redis, availability TTL 30 s | Cheaper reads vs up to 30 s stale; `SpaceChanged` evicts early. Never used to confirm (NFR-02). |
| Queue / Cola | Service Bus or SQS behind `IMessageTransport` | At-least-once + inbox = effectively once; costs eventual consistency (ADR-008, 009, 019). |
| Database / Base | SQL Server `FaroDb` + `FaroBilling` | One writer, strong consistency, unique constraint against double booking (ADR-002). Not NoSQL: the invariant is relational. |
| CDN | Static front (Angular) | Immutable hashed assets; not needed for the API. |
| Vector store / Vectores | pgvector in faro-ai | Separate from SQL: different access pattern; see `docs/system-design-ai.md`. |

CAP choice / Elección CAP: bookings choose **consistency** (refuse rather than double-book, NFR-02); availability reads choose **availability** (serve cache). Different data, different choice.

## 4. Failure modes and degradation / Modos de falla y degradación

| Failure / Falla | What the user sees / Qué ve el usuario | Mechanism / Mecanismo |
|---|---|---|
| Redis down | Slower availability (SQL direct) | Cache-aside falls through; p95 may exceed 300 ms. |
| Billing down or slow | Booking stays "pending payment", polling (FE-08) | Outbox keeps commands; saga timeout cancels (BR-53). |
| Broker down | Bookings accepted, payment delayed | Outbox publisher retries; nothing lost. |
| Payment provider timeout | Same payment key retried: one charge (UC-63) | Idempotency key; circuit breaker. |
| faro-ai or model down | Assistant 503, rest of the API works (NFR-61) | Timeout, breaker, no retries. |
| SQL down | Read-only is impossible; 503 | Single point of failure at 1x: accepted, see section 6. |

## 5. What changes at 10x and 100x / Qué cambia con 10x y 100x

**10x (150 reads/s, 8 writes/s):** nothing structural. Run 2 to 3 API replicas (stateless), keep one SQL primary, add a read replica for reports (the 5x reads from the postmortem `2026-12-14` showed the cost of report scans), raise Redis TTL only if p95 requires.

**100x (1,500 reads/s, 77 writes/s, 460 msgs/s):**

1. **Availability reads:** Redis hit rate matters most; at 95 % SQL sees 77 reads/s, at 80 % it would see 308/s. Measure the hit rate before adding anything.
2. **Hot-space contention:** keep the unique constraint; add a per-space short lock/queue only if retries exceed a threshold (no counter for rejected bookings or cache hits exists today: `FaroTelemetry` has only bookings created, payment results and message counters; add them before relying on this rule).
3. **Billing:** partition the command queue by tenant (SQS FIFO message group or Service Bus session) so one noisy tenant cannot starve the others; see RFC-001.
4. **Data:** 55 GB/year is small for SQL Server; partition `bookings` by month only when index maintenance windows hurt, not before.
5. **Sharding by tenant** is the escape hatch (tenant id is already in every key, NFR-13), deferred until one primary cannot hold writes: not expected at 100x with these assumptions.

Do not do early / No hacer antes: microservices beyond Billing and faro-ai, event sourcing, multi-region. ADR-007's own caveat applies: operational cost vs isolation.

## 6. Evolution and migration / Evolución y migraciones

**EN:** Every change so far was a strangler step behind a port: Billing out of the monolith (ADR-007), transport behind `IMessageTransport` (ADR-019), model behind `ChatModel` (ADR-017). Rule to keep: new dependency = a port, an adapter, a test of the contract, then switch by configuration; the old path stays until the new one has run in dev and prod.
**ES:** Cada cambio fue un paso «strangler» detrás de un puerto. Regla: dependencia nueva = puerto, adaptador, prueba del contrato y cambio por configuración; lo viejo queda hasta que lo nuevo corra en dev y prod.

## 7. Leading: review, estimate, negotiate, mentor / Liderar: revisar, estimar, negociar, acompañar

**EN:** The roadmap asks for these skills; they are practiced with people, so this section gives the method with real Faro examples, and the practice itself (a design review you lead, a person you mentor) is Patricio's, at work.
**ES:** El roadmap los pide; se practican con personas. Acá va el método con ejemplos reales de Faro; la práctica (una revisión que liderás, una persona que acompañás) es de Patricio, en el trabajo.

| Skill / Habilidad | Method / Método | Faro example / Ejemplo en Faro |
|---|---|---|
| **Lead a design review** / Liderar una revisión de diseño | Send the RFC 2 days before; ask each reviewer for one risk and one alternative; time-box; end with decision, owner and date written down. | RFC-001 section 10 (decision requested) and section 9 (open questions). |
| **Code review that teaches** / Revisión que enseña | Say the rule and the why, not only the fix; link the incident; ask a question before prescribing; separate blocking from nit. | Postmortem `2026-12-14`: dropping "redundant" indexes made reads 5x costlier; a teaching comment: "before deleting an index, check its usage (TD-04) and name the query that needs it". |
| **Estimate** / Estimar | Three points (optimistic, likely, pessimistic), list the assumptions, name what would change the number, re-estimate at the first checkpoint. | RFC-001 rollout: sandbox shadow, pilot tenant, everyone; each phase gets its own range once the provider is known. |
| **Negotiate scope** / Negociar alcance | Offer what fits, what moves to the next step and what is out, with the cost of each; write it down. | BR-52 (credit note) left out in v0.9; real AWS and Azure discarded for cost (premise 17, TD-35); each has a stated alternative. |
| **Mentor** / Acompañar | 2 or 3 observable written goals, a weekly 30 minute slot, feedback on one concrete artifact, a review date. | Pair on one ADR from draft to merged; goals: "writes an ADR with alternatives", "leads one design review". |

## 8. Script for the 10 to 15 minute video / Guion del video de 10 a 15 minutos

(Recording is Patricio's; in English first for practice, then Spanish.) / (La grabación es de Patricio.)

| Min | Show / Mostrar | Say / Decir |
|---|---|---|
| 0:00-1:00 | Title, domain in one sentence | Problem, users, what is out of scope. |
| 1:00-3:00 | C4 context + containers (`architecture.md` 1, 2) | Who talks to whom; why two databases. |
| 3:00-6:00 | Saga sequence (`architecture.md` 5) | One request end to end; the single-charge guarantee. |
| 6:00-8:00 | Load table (section 2) | Numbers, how derived, what breaks first. |
| 8:00-10:00 | Failure table (section 4) | What the user sees when each piece fails. |
| 10:00-12:00 | 10x and 100x (section 5) | What I would and would not change, and why. |
| 12:00-14:00 | RFC-001 summary | The big decision, alternatives, risks. |
| 14:00-15:00 | Close | What I would do differently; open questions. |

Self-check after recording / Autoevaluación: did I justify every piece with a number or a failure? Did I say what I would not do?
