# faro-ai

Status: current

**EN:** The Faro support assistant and booking agent as its own Python service (steps 15B and 15C, v0.15.2): FastAPI, Pydantic, RAG over pgvector, the model behind a small protocol (Fake, Ollama, Anthropic). Only the .NET API calls it. Contract: `openapi.json` (generated, committed; the .NET client in `src/Faro.Ai/Generated` comes from it with NSwag). Decisions: `docs/adr/ADR-017-faro-ai-python.md`. Usage and configuration: `docs/ai.md`.
**ES:** El asistente de soporte de Faro como servicio Python propio. Solo lo llama la API .NET.

**Python runs only inside containers on the development PC / Python corre solo en contenedores en la PC de desarrollo** (order 2026-12-13). Never `python`, `pip` or `uv` on the host.

```powershell
docker build -t faro-ai:dev -f deploy/docker/Ai.Dockerfile .   # runs ruff, mypy (strict) and pytest first; no image if they fail
docker build --target devdeps -t faro-ai-dev -f deploy/docker/Ai.Dockerfile .   # tools only, to work with the source mounted (see docs/ai.md)
```

Layout / Estructura: `src/faro_ai` (`main.py` app and contract, `assistant.py` RAG pipeline, `chat.py` providers, `embeddings.py`, `store.py` pgvector, `tools.py` availability tool, `telemetry.py`; step 15C: `agent.py` LangGraph booking agent, `agent_service.py` runs and resumes threads, `gateway.py` MCP client, `safety.py` masking and token budget), `tests/` (pytest; `evals/cases.json` = the 40 labeled cases, `evals/judge_labels.json` = the human labels for the judge, `evals/recorded.json` = the recorded real-model run the CI gate re-judges, `evalkit.py`; `test_store_pg.py` and `test_agent_pg.py` need `FARO_AI_TEST_PG`), `uv.lock` (pinned by uv inside the image).
