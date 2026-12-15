"""FastAPI app: the contract of faro-ai (UC-129). The .NET API is the only caller: it authenticates the user, takes the tenant from the token, builds the policies and sends the user's token for the availability tool.
App FastAPI: el contrato de faro-ai. La API .NET es la única que llama: autentica al usuario, toma el tenant del token, arma las políticas y envía el token del usuario para la herramienta."""

import hmac
import json
import sys
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager
from dataclasses import dataclass
from typing import Annotated, Any
from uuid import UUID

import anthropic
import httpx
from fastapi import Depends, FastAPI, Header, HTTPException, Request
from fastapi.responses import JSONResponse

from faro_ai import __version__, telemetry
from faro_ai.assistant import Assistant
from faro_ai.chat import AnthropicChat, ChatModel, FakeChat, OllamaChat
from faro_ai.config import Provider, Settings
from faro_ai.embeddings import Embedder, FakeEmbedder, OllamaEmbedder
from faro_ai.models import AskRequest, AskResponse, InvalidQuestionError, Problem, UnavailableError
from faro_ai.store import InMemoryStore, PgVectorStore, PolicyStore
from faro_ai.tools import availability_tool

SERVICE_KEY_HEADER = "X-Faro-Service-Key"


@dataclass
class Services:
    assistant: Assistant
    store: PolicyStore
    api: httpx.AsyncClient  # the .NET API, for the availability tool / la API .NET


def problem(status: int, title: str, detail: str, kind: str) -> JSONResponse:
    body = Problem(type=f"urn:faro:problem:{kind}", title=title, status=status, detail=detail)
    return JSONResponse(body.model_dump(exclude_none=True), status_code=status, media_type="application/problem+json")


async def build_services(s: Settings) -> tuple[Services, list[Any]]:
    """Chooses the provider from configuration (UC-120): changing it needs no code change and no change in the .NET API. / Elige el proveedor por configuración."""
    closers: list[Any] = []
    embedder: Embedder
    chat: ChatModel
    if s.provider == Provider.FAKE:
        embedder, chat = FakeEmbedder(s.embedding_dimensions), FakeChat()
    else:
        ollama = httpx.AsyncClient(base_url=s.ollama_url, timeout=s.timeout_seconds)
        closers.append(ollama)
        # Anthropic has no embeddings endpoint: embeddings are local (Ollama) unless the fake provider is on. / Anthropic no tiene embeddings: son locales.
        embedder = OllamaEmbedder(ollama, s.ollama_embedding_model)
        if s.provider == Provider.OLLAMA:
            chat = OllamaChat(ollama, s.ollama_chat_model)
        else:
            key = s.anthropic_api_key.get_secret_value()
            if not key:
                raise RuntimeError("Set FARO_AI_ANTHROPIC_API_KEY. / Configurá FARO_AI_ANTHROPIC_API_KEY.")
            chat = AnthropicChat(anthropic.AsyncAnthropic(api_key=key, timeout=s.timeout_seconds), s.anthropic_model)
    store: PolicyStore
    if s.vector_dsn:
        pg = await PgVectorStore.create(s.vector_dsn, s.embedding_dimensions)
        closers.append(pg)
        store = pg
    else:
        store = InMemoryStore()
    api = httpx.AsyncClient(base_url=s.api_base_url, timeout=15)
    closers.append(api)
    return Services(Assistant(chat, embedder, store, s, s.provider.value), store, api), closers


def create_app(settings: Settings | None = None, services: Services | None = None) -> FastAPI:
    cfg = settings or Settings()

    @asynccontextmanager
    async def lifespan(app: FastAPI) -> AsyncIterator[None]:
        closers: list[Any] = []
        if services is None:
            key = cfg.service_key.get_secret_value()
            if len(key) < 16:
                raise RuntimeError("Set FARO_AI_SERVICE_KEY (16+ characters). / Configurá FARO_AI_SERVICE_KEY (16+ caracteres).")
            app.state.services, closers = await build_services(cfg)
        yield
        for c in closers:
            await (c.aclose() if isinstance(c, httpx.AsyncClient) else c.close())

    app = FastAPI(
        title="Faro AI",
        version=__version__,
        summary="Support assistant: RAG over tenant policies with citations. / Asistente de soporte: RAG sobre políticas del tenant con citas.",
        lifespan=lifespan,
    )
    if services is not None:
        app.state.services = services  # injected (tests): no lifespan needed / inyectado (tests)
    telemetry.setup(app, cfg.otlp_endpoint, __version__)

    def svc(request: Request) -> Services:
        found: Services = request.app.state.services
        return found

    def require_service_key(x_faro_service_key: Annotated[str | None, Header(alias=SERVICE_KEY_HEADER, include_in_schema=False)] = None) -> None:
        expected = cfg.service_key.get_secret_value()
        if not expected or not x_faro_service_key or not hmac.compare_digest(expected.encode(), x_faro_service_key.encode()):
            raise HTTPException(status_code=401, detail="Unauthorized")

    @app.exception_handler(InvalidQuestionError)
    async def _invalid(_: Request, e: InvalidQuestionError) -> JSONResponse:
        return problem(400, "Bad request", str(e), "bad-request")

    @app.exception_handler(UnavailableError)
    async def _unavailable(_: Request, e: UnavailableError) -> JSONResponse:
        return problem(503, "Assistant unavailable", str(e), "assistant-unavailable")

    @app.exception_handler(HTTPException)
    async def _http(_: Request, e: HTTPException) -> JSONResponse:
        return problem(e.status_code, "Unauthorized" if e.status_code == 401 else "Error", str(e.detail), "unauthorized" if e.status_code == 401 else "error")

    @app.get("/health/live", include_in_schema=False)
    async def live() -> dict[str, str]:
        return {"status": "Healthy"}

    @app.get("/health/ready", include_in_schema=False)
    async def ready(request: Request) -> JSONResponse:
        try:
            await svc(request).store.ping()
        except Exception:
            return JSONResponse({"status": "Unhealthy"}, status_code=503)
        return JSONResponse({"status": "Healthy"})

    @app.post(
        "/v1/tenants/{tenant_id}/assistant/ask",
        operation_id="askAssistant",
        response_model=AskResponse,
        responses={400: {"model": Problem}, 401: {"model": Problem}, 503: {"model": Problem}},
        dependencies=[Depends(require_service_key)],
        summary="Ask the support assistant; answers cite their sources / Preguntar al asistente; las respuestas citan sus fuentes",
    )
    async def ask(
        tenant_id: UUID,
        body: AskRequest,
        request: Request,
        authorization: Annotated[
            str,
            Header(
                description="The user's own bearer token, used only by the availability tool / El token del usuario, usado solo por la herramienta de disponibilidad"
            ),
        ] = "",
    ) -> AskResponse:
        s = svc(request)
        tenant = str(tenant_id)
        tool = availability_tool(s.api, tenant, authorization or None)
        return await s.assistant.ask(tenant, body.question, body.today, body.policies, tool)

    return app


def openapi_json() -> str:
    """Deterministic OpenAPI document, committed as openapi.json; the .NET client is generated from it. / Documento OpenAPI determinista; el cliente .NET se genera desde él."""
    doc = create_app(Settings(service_key="x" * 16), services=None).openapi()
    return json.dumps(doc, indent=2, ensure_ascii=False, sort_keys=True) + "\n"


if __name__ == "__main__":  # python -m faro_ai.main > openapi.json
    sys.stdout.write(openapi_json())
