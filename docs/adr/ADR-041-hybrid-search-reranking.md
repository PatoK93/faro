# ADR-041: Hybrid search and optional re-ranking in faro-ai / Búsqueda híbrida y re-ranking opcional en faro-ai

Status: current

Date / Fecha: 2026-12-20 · Gaps step 15 · Spec: UC-234, NFR-126 · Extends / Amplía: ADR-016, ADR-018

**Context / Contexto.** EN: Since step 15 faro-ai retrieves policy chunks only by cosine similarity in pgvector. An embedding is good at meaning and weak at exact terms (a room name, a code, a plural it did not see together): a question that names "Aurora" can miss the one chunk that says "Aurora". The roadmap gaps for step 15 ask for hybrid search and re-ranking.
ES: Desde el paso 15 faro-ai recupera fragmentos solo por similitud de coseno en pgvector. Un embedding capta el sentido y falla con términos exactos (un nombre de sala, un código): una pregunta que nombra "Aurora" puede perder el fragmento que dice "Aurora". Los huecos del paso 15 piden búsqueda híbrida y re-ranking.

**Decision / Decisión.**
1. **EN:** Two lists per tenant, fused with Reciprocal Rank Fusion (k = 60, the value of the original paper; 20 candidates each): cosine (HNSW, as before) and Postgres full text (generated `tsvector` column with the `spanish` dictionary and a GIN index; the question becomes an OR of its stemmed terms, because `plainto_tsquery` ANDs them and a natural question almost never matches every term). RRF works on ranks, so the two scores (cosine and `ts_rank`) never need to be put on one scale. In memory (tests) the same fusion runs on a word overlap.
   **ES:** Dos listas por tenant fusionadas con RRF (k = 60, 20 candidatos cada una): coseno y texto completo de Postgres (columna `tsvector` generada con diccionario español e índice GIN; la pregunta pasa a un OR de sus términos). RRF usa posiciones, así que no hay que llevar los dos puntajes a una misma escala.
2. **EN:** The similarity gate stays (`min_similarity` 0.35); a chunk the full text also found passes from `keyword_min_similarity` (0.2), so an exact term can bring in a chunk whose meaning is close but not close enough. The quarantine of chunks that give orders (ADR-018) runs after, unchanged, and the tenant filter is in both queries.
   **ES:** El piso de similitud sigue (0,35); un fragmento que también encontró el texto completo pasa desde 0,2. La cuarentena (ADR-018) corre después, igual, y el filtro por tenant está en las dos consultas.
3. **EN:** Re-ranking is optional and **off by default** (`FARO_AI_RERANK=none`): with `llm`, the search returns 2 x top_k and one call to the chat model returns an order as `{"order": [3, 1, 2]}`, validated (only positions it was given, no repeats; the rest keep the fused order); a malformed answer or a model error keeps the fused order. A cross-encoder is the usual re-ranker, but Ollama has no re-rank endpoint and a second model server is not worth it here.
   **ES:** El re-ranking es opcional y **apagado por defecto**: con `llm` la búsqueda trae el doble y una llamada al modelo devuelve un orden validado; si la respuesta no sirve o el modelo falla, queda el orden fusionado. Un cross-encoder sería lo habitual, pero Ollama no tiene endpoint de re-rank.
4. **EN:** `FARO_AI_HYBRID_SEARCH=false` goes back to vector only, with no schema change (the `tsv` column is generated and harmless).
   **ES:** `FARO_AI_HYBRID_SEARCH=false` vuelve a solo vector sin cambiar el esquema.

**Measured / Medido (real evaluation, `gemma4:12b` + `nomic-embed-text`, 20 cases, `tests/test_eval_real.py`):**

| Retrieval | Pass rate | Judge agreement | Context relevance | Time | Model calls |
|---|---|---|---|---|---|
| Vector only (recording before this step) | 0.95 | 0.875 | 19/19 | 547 s | n/a |
| Hybrid (new recording) | 0.925 | 0.875 | 19/19 | 585 s | 42 |
| Hybrid + LLM re-ranking | 0.925 | 0.875 | 19/19 | 941 s | 72 |

**EN:** The two tool cases (`tool-availability-nido`, `tool-fixed-tenant`) failed before and after, the same way (the model answers "No lo sé" after a correct tool call): it is the tool step, not retrieval. The third failure (`cross-tenant`) is the same refusal as before, word for word; the judge marked it unfaithful this time (judge noise). Context relevance was already 19/19, so on this small corpus hybrid search changes no grade: its value is the exact-term case, proven by `tests/test_hybrid.py` and the pgvector test, and the safety it adds for bigger corpora. Re-ranking adds 30 model calls and 61% more time for the same result, which is why it stays off.
**ES:** Los dos casos de herramienta fallaban antes y después, igual: es el paso de la herramienta, no la recuperación. La tercera falla es la misma negativa de antes, palabra por palabra; esta vez el juez la marcó (ruido del juez). La relevancia del contexto ya era 19/19: en este corpus chico la búsqueda híbrida no cambia notas; su valor es el término exacto (probado en las pruebas) y la seguridad para corpus más grandes. El re-ranking suma 30 llamadas y 61% más de tiempo para el mismo resultado: queda apagado.

**Consequences / Consecuencias.** EN: One more index per tenant chunk table (GIN), one more query in the same round trip (one SQL statement with CTEs). The .NET version of the same design (Npgsql + Pgvector, Microsoft.Extensions.AI) lives in `dotnet-labs/step-15-ai-dotnet`. Azure AI Search, the managed equivalent, is not used (premise 17).
ES: Un índice GIN más, una consulta más en el mismo viaje (una sentencia con CTE). La versión .NET está en `dotnet-labs/step-15-ai-dotnet`. Azure AI Search no se usa (premisa 17).
