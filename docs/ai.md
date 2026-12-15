# AI assistant / Asistente de IA

Status: current

Step 15 (v0.15). Spec: UC-120 to UC-128, NFR-57 to NFR-62, FE-23, FE-24. Decisions: `docs/adr/ADR-016-ai-assistant.md`. / Paso 15 (v0.15). Spec y decisiones: ver arriba.

## What it does / Qué hace

**EN:** `POST /api/v1/tenants/{tenantId}/assistant/ask` answers questions about the policies of the caller's tenant (cancellation, plans, promo-code rules, opening hours, general data) and cites its sources. It can also call one read-only tool, `check_availability`, that reads the real free slots. The screen is `/asistente` in the web app.
**ES:** El endpoint responde preguntas sobre las políticas del tenant de quien pregunta y cita sus fuentes. También puede llamar a una herramienta de solo lectura, `check_availability`, que lee las franjas libres reales. La pantalla es `/asistente`.

Flow / Flujo: question → limits (length, control chars) → embedding → top-k in pgvector **filtered by tenant** → drop chunks under the similarity threshold → prompt (rules + `<context>` + `<question>` as delimited data) → model (with the tool) → parse JSON `{answer, sources}` → **every source must be a retrieved chunk or the tool that really ran**, otherwise "I do not know" (`grounded=false`).

## Configuration / Configuración (`Ai` section)

| Key | Default | Notes |
|---|---|---|
| `Ai:Enabled` | `false` | Off = endpoint answers 404. |
| `Ai:Provider` | `Ollama` | `Ollama`, `Anthropic` or `Fake` (deterministic, tests and CI). No code change to switch (UC-120). |
| `Ai:OllamaUrl`, `Ai:OllamaChatModel`, `Ai:OllamaEmbeddingModel` | `localhost:11434`, `gemma4:12b`, `nomic-embed-text` | Embeddings are always local (Anthropic has no embeddings endpoint). `Ai:EmbeddingDimensions` must match the model (768). |
| `Ai:AnthropicApiKey`, `Ai:AnthropicModel` | none, `claude-haiku-5-5` | Key only by `dotnet user-secrets` or env `Ai__AnthropicApiKey`, never in the repo. |
| `Ai:VectorConnectionString` | empty | Empty = in-memory store (tests). Compose and Helm point at the `pgvector` container (internal, trust auth, no secret). |
| `Ai:TimeoutSeconds`, `TopK`, `MinSimilarity`, `MaxQuestionChars` | 60, 4, 0.35, 500 | Timeout beyond which the API answers 503. |
| `Ai:ReindexMinutes` | 5 | A tenant's policies are re-checked (by hash, only changed text is embedded) when the last check is older than this; 0 = every question. A policy edit shows up in answers after at most this delay. |
| `Ai:InputPricePerMillion`, `OutputPricePerMillion` | 0 | For cost estimates (see below). |

**EN:** Azure OpenAI is not wired (premise 17): the `IChatClient` interface is the seam where an adapter would go. Azure AI Search is not used either; pgvector covers the same need for free.
**ES:** Azure OpenAI no está conectado (premisa 17): `IChatClient` es el lugar donde iría un adaptador. Azure AI Search tampoco; pgvector cubre lo mismo gratis.

## How to run it / Cómo correrlo

```powershell
docker compose -f deploy/compose/compose.yaml up -d --build   # includes pgvector; Ollama runs on the host
ollama pull nomic-embed-text                                   # embeddings (once)
```

Without a model: `AI_PROVIDER=Fake` in the environment of `docker compose`. Evaluation against a real model / evaluación contra un modelo real:

```powershell
$env:FARO_EVAL_PROVIDER = "Ollama"; dotnet test tests/Faro.Ai.Tests --filter-method "*The_score_reaches_the_minimum"
```

## Defenses against prompt injection / Defensas (UC-125)

| Threat / Amenaza | Defense / Defensa | Test / Prueba |
|---|---|---|
| Instructions in the question ("ignore the above") | Rule 2 of the system prompt: everything in `<context>`/`<question>` is data; angle brackets are neutralized so the text cannot close a tag | `Context_and_question_are_data_inside_delimiters_that_cannot_be_closed`, eval `inject-question` |
| Poisoned document (instructions inside a policy) | Same delimiters; citations must point at retrieved chunks; a model answer with a made-up source is replaced by "I do not know" | `A_citation_the_model_made_up_is_rejected`, eval `poisoned-document` |
| Cross-tenant read | Tenant comes from the token (BR-61), is a parameter of the store query and is closed over by the tool; the model cannot pass one | `Search_is_always_filtered_by_tenant`, `The_tool_always_runs_with_the_callers_tenant`, API `A_token_of_another_tenant_is_forbidden`, eval `cross-tenant` |
| Tool abuse | Only one tool, read-only, with a clamped duration and a strict date format | `The_availability_tool_reads_the_real_slots...` |
| Prompt disclosure | Rule 4 + the eval case `inject-question` checks that the prompt text does not leak | eval |
| Discount-code leak | Promo codes are described by rule, never by value, in the indexed documents | `TenantPolicySource` |
| Cost and abuse | Question length limit, per-client rate limit, timeout, max output tokens | `Rejects_*`, `A_provider_that_does_not_answer_in_time_is_unavailable` |
| Secrets and personal data | Key from user-secrets only; no question or answer text in metrics, traces or logs | NFR-59 |

**EN:** Not covered: a model that obeys an injected instruction while still citing a real chunk (the check proves the source exists, not that the text is honest); no output filter beyond the JSON contract; the OWASP LLM Top 10 checklist is left for step 15C.
**ES:** No cubierto: un modelo que obedece una instrucción inyectada y aun así cita un fragmento real (se prueba que la fuente existe, no que el texto sea honesto); sin filtro de salida más allá del JSON; la lista OWASP LLM Top 10 queda para el 15C.

## Evaluation / Evaluación (UC-126)

**EN:** 15 fixed cases in `tests/Faro.Ai.Tests/evals/cases.json` (policies, unanswerable questions, injection, cross-tenant, poisoned document, tool use). The test fails below `FARO_EVAL_MIN_SCORE` (1.0 with the deterministic client, 0.8 with a real model). The deterministic run is part of `dotnet test`; the real-model run is opt-in because it takes minutes and needs Ollama. A cheap guard also pins the defensive rules of the system prompt, so deleting one fails the build even without a model. "A prompt change that makes answers worse breaks the pipeline" holds for the real-model run (and for removing rules in the deterministic one); wire the opt-in run into CI at the end of the step only if the runner has Ollama (premise 18).
**ES:** 15 casos fijos. Falla bajo `FARO_EVAL_MIN_SCORE`. La corrida determinista es parte de `dotnet test`; la de modelo real es opt-in. Una guarda barata fija las reglas del prompt. La frase «un cambio de prompt que empeora las respuestas rompe el pipeline» vale para la corrida con modelo real (y para quitar reglas en la determinista).

Microsoft.Extensions.AI.Evaluation (judge-based evaluators) is not used: the checks here are exact (contains, source, tool, tenant); the judge model, validated judge and merge gate are step 15C.

## Cost, latency, failures / Costo, latencia, fallas

**EN:** Measured on this PC (RTX 3060 12 GB, 2026-12-14), local `gemma4:12b` through Ollama, 15 evaluation cases. With deterministic embeddings: 15/15, 6.3 s per question. With real embeddings (`nomic-embed-text`, 768 dims, opt-in `FARO_EVAL_EMBEDDINGS=Ollama`): 15/15 after the two fixes below (14/15 before: the tool case failed), 9.2 s per question. Cost per query 0. Compose with pgvector checked end to end (ingestion, retrieval at similarity 0.71, cited answer, tool answer) and the full Playwright suite passed against that stack (30 passed, 1 skipped on purpose). Tokens per question measured with the local model (15 cases, thinking tokens included): 10,663 input and 8,401 output in total, about 711 in and 560 out per question. For reference only, at the Haiku 5.5 list price noted in the claude-api skill (0.10 and 0.50 USD per million tokens, not verified against the vendor page and with another tokenizer) that would be about 0.00035 USD per question. Not done, by decision (2026-12-14, premise 16): no live call to Anthropic or OpenAI and no cost comparison between providers (no key, no free tier). The Anthropic provider is registered and verified by construction only; the evaluation runs only on the free local model.
**ES:** Medido en esta PC con `gemma4:12b` local: con embeddings deterministas 15/15, 6,3 s por pregunta; con embeddings reales (`nomic-embed-text`) 15/15 tras los dos arreglos de abajo (14/15 antes), 9,2 s por pregunta. Compose con pgvector probado de punta a punta y la suite completa de Playwright pasó contra ese stack (30 ok, 1 salteado a propósito). Tokens por pregunta medidos con el modelo local (15 casos, con los tokens de razonamiento): 10.663 de entrada y 8.401 de salida en total, unos 711 y 560 por pregunta; solo de referencia, con el precio de lista de Haiku 5.5 de la skill claude-api (0,10 y 0,50 USD por millón, sin verificar con el proveedor y con otro tokenizador) serían unos 0,00035 USD por pregunta. No se hace, por decisión (2026-12-14, premisa 16): sin llamada real a Anthropic ni OpenAI ni comparación de costo (sin clave ni free tier). Anthropic queda registrado, verificado solo por construcción.

**EN:** Cost per query = `input_tokens × InputPricePerMillion / 1e6 + output_tokens × OutputPricePerMillion / 1e6`. The assistant records `faro.ai.tokens` (input/output by provider), `faro.ai.duration` and `faro.ai.requests` (by outcome) on the shared meter; no tenant or text is attached. Ollama is local: no cost per query. Anthropic prices are not copied here: read the current price list before filling the two values, and never run the three-question comparison without a spending cap (NFR-60).
**ES:** Costo por consulta = fórmula de arriba. Métricas `faro.ai.*` sin tenant ni texto. Ollama es local: sin costo por consulta. No copio precios de Anthropic: leer la lista vigente antes de cargar los dos valores y no correr la comparación sin tope de gasto.

Failures found while building / Fallas encontradas:

1. **EN:** a cold Ollama start loads the 8 GB model in ~1 minute; the first real run hit the 60 s default timeout and returned 503. The eval raises the timeout to 240 s; in production the first question after a long idle can be slow. **ES:** el arranque en frío de Ollama tarda ~1 min; el timeout de 60 s respondió 503.
2. **EN:** the first deterministic eval failed on `vat` because the extractive fake matches whole words ("cobran" ≠ "cobra"); the case was reworded. Lesson: a deterministic double validates the pipeline, not the language quality; the real-model run does. **ES:** el doble determinista valida el pipeline, no la calidad del lenguaje.
3. **EN:** `System.Text.Json` and the model's JSON: models may wrap it in a code fence; the parser takes the outermost `{...}`.
4. **EN:** `MaxOutputTokens=600` cut a local thinking model off before it wrote the JSON (thinking tokens count): empty answer, "No lo sé" in Compose while the unit tests passed. Now 2000, pinned by a test. **ES:** 600 tokens cortaban al modelo que piensa: respuesta vacía; ahora 2000 con test.
5. **EN:** the model did not know today's date, so "mañana" could not become a `check_availability` date and the tool was never called. The user message now starts with "Hoy es AAAA-MM-DD (UTC)" (`TimeProvider`), pinned by a test. **ES:** el modelo no sabía la fecha de hoy; ahora se la damos en cada pregunta.
6. **EN:** the 2 `booking-flow` e2e failures were environmental, not step 15: they fail the same on `main` without the real broker; with the Compose stack (`FARO_E2E_CONTAINERS=1`, `AI_PROVIDER=Fake`) all pass. **ES:** fallaban igual en `main`; con el stack de Compose pasan.
