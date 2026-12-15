# faro-ai

Status: current

**EN:** The Faro support assistant as its own Python service (step 15B, v0.15.1): FastAPI, Pydantic, RAG over pgvector, the model behind a small protocol (Fake, Ollama, Anthropic). Only the .NET API calls it. Contract: `openapi.json` (generated, committed; the .NET client in `src/Faro.Ai/Generated` comes from it with NSwag). Decisions: `docs/adr/ADR-017-faro-ai-python.md`. Usage and configuration: `docs/ai.md`.
**ES:** El asistente de soporte de Faro como servicio Python propio. Solo lo llama la API .NET.

**Python runs only inside containers on the development PC / Python corre solo en contenedores en la PC de desarrollo** (order 2026-12-13). Never `python`, `pip` or `uv` on the host.

```powershell
docker build -t faro-ai:dev -f deploy/docker/Ai.Dockerfile .   # runs ruff, mypy (strict) and pytest first; no image if they fail
docker build --target devdeps -t faro-ai-dev -f deploy/docker/Ai.Dockerfile .   # tools only, to work with the source mounted (see docs/ai.md)
```

Layout / Estructura: `src/faro_ai` (`main.py` app and contract, `assistant.py` RAG pipeline, `chat.py` providers, `embeddings.py`, `store.py` pgvector, `tools.py` availability tool, `telemetry.py`), `tests/` (pytest; `evals/cases.json` = the 15 fixed cases; `test_store_pg.py` needs `FARO_AI_TEST_PG`), `uv.lock` (pinned by uv inside the image).
