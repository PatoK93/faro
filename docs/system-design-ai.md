# Design: assistant with RAG and agents for 1,000 concurrent customers / Diseño: asistente con RAG y agentes para 1.000 clientes simultáneos

Status: current

Step 17 (no code change). Spec: UC-151. Builds on `docs/ai.md`, ADR-016, ADR-017, ADR-018, ADR-019 and `docs/system-design.md`. / Paso 17. Parte de los docs citados.

**EN:** Nothing here was deployed or called: no real model is used in this project (TD-22, premises 16 and 17). Token counts per question are **measured** (711 input, 560 output, `docs/ai.md`, local model); activity levels are **assumptions**; prices come from **third-party pages that quote the provider's list (search of 2026-12-16)** and are marked unverified: read the official price page before using any figure for a decision.
**ES:** Nada se desplegó ni se llamó: no se usa un modelo real (TD-22). Los tokens por pregunta son **medidos**; la actividad es un **supuesto**; los precios vienen de páginas de terceros y no están verificados: leer la lista oficial antes de decidir.

## 1. Requirements / Requisitos

- 1,000 customers chatting at the same time, each asks one question every 5 minutes during an 8 h day, 22 days a month. / 1.000 clientes simultáneos, una pregunta cada 5 min, 8 h, 22 días.
- Answers grounded in the tenant's own policies with citations; no cross-tenant leakage (NFR-13, BR-61). / Respuestas con fuentes del propio tenant.
- Agent mode: read-only tool `check_availability`; writes need explicit user approval (ADR-018). / Escrituras con aprobación.
- Answer p95 under 8 s; assistant failure must not affect bookings (NFR-61). / Una falla del asistente no afecta reservas.

## 2. Load / Carga

| | Value | Derivation |
|---|---|---|
| Questions/s at peak | **3.3** | 1,000 / 300 s |
| Questions/month | **2.11 M** | 1,000 x 12/h x 8 h x 22 |
| Model calls per question | 1.15 | 15 % use the tool: one extra call |
| In-flight calls at peak | ~11 | 3.3/s x 1.15 x ~3 s per call |

## 3. Architecture / Arquitectura

```mermaid
flowchart LR
    web["Faro.Web<br/>Assistant screen"] --> api["Faro.Api<br/>auth, tenant, policies"]
    api --> cache[("Redis<br/>answer cache<br/>key: tenant + policy hash + normalized question")]
    api -- "miss" --> ai["faro-ai x2 to 3<br/>RAG, tool loop"]
    ai --> vec[("pgvector<br/>filtered by tenant")]
    ai --> router{"Router"}
    router -- "90 %" --> small["Small model<br/>(Haiku class)"]
    router -- "10 % hard" --> big["Large model<br/>(Sonnet class)"]
    ai -- "check_availability<br/>user token" --> api
    api --> q[("Job queue<br/>batch re-embed, evals")]
    q --> ev["Eval and re-index workers"]
```

| Where it goes / Dónde va | Why / Por qué |
|---|---|
| **RAG** in faro-ai, pgvector filtered by tenant | Policies are small (hundreds of chunks per tenant): no dedicated vector database needed; hash-based indexing already exists (ADR-017). |
| **Answer cache** in Redis | Many questions repeat ("cancellation policy"); key includes the policy hash so an edit invalidates by itself; never caches answers that used the tool (data changes). |
| **Job queue** | Not on the answer path. Used for re-embedding after large policy changes, nightly evals and anything slow; same transport as Billing (`IMessageTransport`). |
| **Evals** | Run in CI with the deterministic Fake provider (15 cases) and nightly against the real model when one exists; a quality drop blocks a model or prompt change (ADR-018). |
| **Router** | Cheap model by default, large one when the small answer fails grounding or the question is multi-step. |

## 4. Monthly cost, with numbers / Costo mensual con números

Prices per million tokens (USD, **unverified, third-party sources**): small model 0.10 input / 0.50 output; large model 2.00 input / 10.00 output. Tokens per call: 711 in, 560 out (measured on a local model: a real model will differ).

| Step / Paso | Small model | Large model |
|---|---|---|
| Cost per call | 711 x 0.10/1M + 560 x 0.50/1M = **0.000351** | 711 x 2/1M + 560 x 10/1M = **0.007022** |
| x 1.15 calls per question | 0.000404 | 0.008075 |
| x 0.7 (30 % answered from cache) | 0.000283 | 0.005653 |
| x 2.112 M questions | **about 598** | **about 11,938** |

| Scenario / Escenario | Monthly USD | Per customer |
|---|---|---|
| All small model | about 598 | 0.60 |
| Router 90 % small + 10 % large (0.9 x 598 + 0.1 x 11,938) | **about 1,732** | **1.73** |
| All large model | about 11,938 | 11.94 |
| Router, no cache (cache saves 30 %) | about 2,474 | 2.47 |

**EN:** Not priced: embeddings (local model in this project, so no API cost, but CPU or GPU time), compute for 2 to 3 faro-ai replicas, Redis, pgvector, logs. They are small next to the model line in the router scenario but must be priced with the real provider's list before a budget is approved. Prompt caching of the fixed instructions (about 300 of the 711 tokens) would cut the input cost slightly; the output tokens dominate (0.00028 of 0.000351 USD per small call), so **reducing output length and routing** save more than caching.
**ES:** No incluido: embeddings, cómputo, Redis, pgvector, logs. El costo lo domina la salida: acortarla y enrutar ahorra más que cachear el prompt.

Cost guard / Tope de costo: tokens-per-hour cap per tenant already exists in memory per replica (TD-30); at 3 replicas the real cap is 3x, move it to Redis before this design.

## 5. When the provider fails or gets expensive / Si el proveedor cae o se encarece

| Event | Response / Respuesta |
|---|---|
| Provider timeout or 5xx | Breaker opens; the API answers 503 ProblemDetails; the rest of Faro works. |
| Primary provider down for minutes | Switch `FARO_AI_PROVIDER` (Anthropic, Bedrock, Ollama) without code change (UC-120, UC-130); Ollama as degraded mode with a smaller model and a banner. |
| Price rises 2x | Router share to the small model up; cache TTL up; output cap down; alert when cost per question exceeds a threshold (metric `faro.ai.*`). |
| Rate limit (429) | Queue with limiter; show "busy, retry" to the user; never retry in a storm (no retries by design, ADR-017). |

## 6. Degradation plan / Plan de degradación

1. **Normal:** cache, then router.
2. **Pressure** (queue depth or cost over threshold): force the small model, shorten answers, disable agent tool use.
3. **Provider down:** cache-only answers and a canned "assistant unavailable" with the tenant's policy pages as links.
4. **Everything down:** assistant screen hides itself (`Ai:Enabled=false` answers 404); bookings unaffected.

## 7. What I would not do and why / Qué no haría

Separate vector database (pgvector is enough at this size), fine-tuning (policies change daily, RAG updates by hash), a framework for orchestration (ADR-017 point 5), write tools without user approval.

## 8. Open points / Puntos abiertos

Verify prices and quotas in the official list; measure real token counts with a real model; decide the router rule with an eval set; no load test was run (cannot be done without a real model).

**See also / Ver también:** `docs/system-design-llm-drills.md` (drills 5 and 6 with interviewer questions), `docs/leadership/estimation.md` (how the numbers above are derived). / simulacros 5 y 6 y cómo se derivan los números.
