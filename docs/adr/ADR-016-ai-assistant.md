# ADR-016: Support assistant with RAG, pgvector and IChatClient / Asistente de soporte con RAG, pgvector e IChatClient

Status: current (decisions 2 to 7 and 10 moved to `services/ai` by ADR-017; behavior unchanged) / (las decisiones 2 a 7 y 10 pasaron a `services/ai` por el ADR-017)

Date / Fecha: 2026-12-14. Step / Paso: 15 (v0.15). Spec: UC-120 to UC-128, NFR-57 to NFR-62, FE-23, FE-24. How to use it: `docs/ai.md`.

## Context / Contexto

**EN:** Roadmap step 15 asks for an assistant with RAG over product documentation with citations, embeddings in PostgreSQL with pgvector, a simple agent with one tool, several model providers behind `IChatClient`, a basic evaluation with 15 fixed cases and `docs/ai.md`. Azure is off the table (premise 17) and paid APIs are kept to the minimum (premise 16).
**ES:** El paso 15 pide un asistente con RAG, pgvector, un agente simple, varios proveedores detrás de `IChatClient`, una evaluación básica de 15 casos y `docs/ai.md`. Sin Azure (premisa 17); APIs pagas al mínimo (premisa 16).

## Decisions / Decisiones

1. **EN:** Corpus = the tenant's own policies, generated from its data (cancellation policy, plans, promo-code rules, locations, general data), not static product docs (Patricio, 2026-12-14). Promo codes are described by rule, never by value.
2. **EN:** `Microsoft.Extensions.AI` 11.1 (`IChatClient`, `IEmbeddingGenerator`, `UseFunctionInvocation`). Providers: Ollama (`OllamaSharp`, default, free), Anthropic (official SDK `Anthropic` 13.x through `AsIChatClient`), and a deterministic `Fake` for tests/CI. Azure OpenAI is not wired (premise 17). The provider is chosen when the client is first resolved from `Ai:Provider`.
3. **EN:** Vectors in PostgreSQL + pgvector (`pgvector/pgvector:pg17`), a **separate database** from SQL Server: Faro's relational model is untouched and the module is removable. Cosine distance, HNSW index, `UNIQUE(tenant_id, hash)`, every query filtered by `tenant_id`. The roadmap says "same relational model with one more column"; that is true of a PostgreSQL-first system, not of Faro (SQL Server, ADR-002), so this deviates on purpose.
4. **EN:** Embeddings are local (Ollama `nomic-embed-text`, 768 dims) because Anthropic has no embeddings endpoint and a paid embedding API is unnecessary.
5. **EN:** The model is asked for JSON in the prompt and the reply is parsed tolerantly, instead of provider-specific structured-output modes, so the same code runs on every provider. Trade-off: a model can break the format; the fallback is "I do not know".
6. **EN:** Citations are validated server-side: a source must be a retrieved chunk or the tool that actually ran. Below `MinSimilarity` no chunk is offered.
7. **EN:** One read-only tool, `check_availability`, over the existing `GetAvailabilityQuery`; the tenant is closed over from the token.
8. **EN:** The tenant is in the route (`/tenants/{tenantId}/assistant/ask`, policy `tenant`, BR-61) like every other endpoint, not only in the token as the first spec text said; the spec was adjusted.
9. **EN:** The evaluation is plain xUnit with exact checks; `Microsoft.Extensions.AI.Evaluation` and judge models go to step 15C.
10. **EN:** Indexing keeps itself current: a tenant's policies are checked on its first question and again when the last check is older than `Ai:ReindexMinutes` (5 by default, 0 = every question). The check is idempotent by hash: unchanged text costs no embedding, changed text replaces the old fragments, removed policies disappear (closes TD-21). A time-based check was chosen over a domain event because the policies are read from the tenant configuration, which has no change event yet; the cost is a delay of at most `ReindexMinutes`. **ES:** el índice se mantiene al día solo: se revisa en la primera pregunta del tenant y de nuevo si la última revisión supera `Ai:ReindexMinutes` (5; 0 = en cada pregunta), por hash. Se eligió revisar por tiempo y no por evento porque la configuración del tenant no emite eventos de cambio; el costo es una demora de hasta `ReindexMinutes`.

## Not applied or not verified / No aplicado o no verificado

- **EN:** Azure OpenAI and Azure AI Search (premise 17). Hybrid search (BM25 + vector), re-ranking, chunk overlap: not done. Streaming responses: not done.
- **EN:** The Anthropic provider is registered and resolves, but no live call was made and none is planned (Patricio decided 2026-12-14: no key, no free tier, premise 16; OpenAI neither); it is verified by construction only.
- **EN:** The three-question cost comparison across providers was not run; only latency with the local model was measured.
- **ES:** No hecho: Azure OpenAI y AI Search, búsqueda híbrida, re-ranking, streaming. Anthropic sin llamada real. Comparación de costo entre proveedores sin correr.
