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
from fastapi.responses import JSONResponse, StreamingResponse
from langgraph.checkpoint.memory import InMemorySaver
from langgraph.checkpoint.postgres.aio import AsyncPostgresSaver
from psycopg.rows import dict_row
from psycopg_pool import AsyncConnectionPool

from faro_ai import __version__, telemetry
from faro_ai.agent_service import AgentService
from faro_ai.assistant import Assistant
from faro_ai.chat import AnthropicChat, BedrockChat, ChatModel, FakeChat, FallbackChat, OllamaChat, make_bedrock_client
from faro_ai.config import Provider, Settings
from faro_ai.embeddings import Embedder, FakeEmbedder, OllamaEmbedder
from faro_ai.gateway import McpGateway
from faro_ai.models import (
    AgentDecisionRequest,
    AgentResponse,
    AgentStartRequest,
    AskRequest,
    AskResponse,
    BudgetExceededError,
    InvalidQuestionError,
    NotFoundError,
    Problem,
    UnavailableError,
)
from faro_ai.store import InMemoryStore, PgVectorStore, PolicyStore
from faro_ai.tools import availability_tool

SERVICE_KEY_HEADER = "X-Faro-Service-Key"
STREAM_CHUNK_WORDS = 3


def sse(event: str, data: dict[str, Any]) -> str:
    """One Server-Sent Event frame. / Un cuadro de Server-Sent Events."""
    return f"event: {event}\ndata: {json.dumps(data, ensure_ascii=False)}\n\n"


async def stream_answer(result: AskResponse) -> AsyncIterator[str]:
    """Streams an ALREADY validated answer: token frames, then citations, then done (UC-235). The model answers one JSON, so the text cannot be cut before its sources are checked; nothing unchecked is ever sent.
    Emite una respuesta YA validada: tokens, citas y fin. El modelo responde un JSON, así que no se envía nada sin validar."""
    words = result.answer.split(" ")
    for i in range(0, len(words), STREAM_CHUNK_WORDS):
        last = i + STREAM_CHUNK_WORDS >= len(words)
        yield sse("token", {"text": " ".join(words[i : i + STREAM_CHUNK_WORDS]) + ("" if last else " ")})
    yield sse("citations", {"citations": [c.model_dump() for c in result.citations]})
    yield sse("done", {"grounded": result.grounded})


@dataclass
class Services:
    assistant: Assistant
    store: PolicyStore
    api: httpx.AsyncClient  # the .NET API, for the availability tool / la API .NET
    agent: AgentService  # booking agent with human approval (step 15C) / agente de reservas con aprobación humana


def problem(status: int, title: str, detail: str, kind: str) -> JSONResponse:
    body = Problem(type=f"urn:faro:problem:{kind}", title=title, status=status, detail=detail)
    return JSONResponse(body.model_dump(exclude_none=True), status_code=status, media_type="application/problem+json")


async def build_services(s: Settings) -> tuple[Services, list[Any]]:
    """Chooses the provider from configuration (UC-120): changing it needs no code change and no change in the .NET API. / Elige el proveedor por configuración."""
    closers: list[Any] = []
    ollama = httpx.AsyncClient(base_url=s.ollama_url, timeout=s.timeout_seconds)
    closers.append(ollama)

    def model_for(provider: Provider) -> ChatModel:
        if provider == Provider.FAKE:
            return FakeChat()
        if provider == Provider.OLLAMA:
            return OllamaChat(ollama, s.ollama_chat_model)
        if provider == Provider.BEDROCK:
            return BedrockChat(make_bedrock_client(s.bedrock_region, s.bedrock_endpoint_url, s.timeout_seconds), s.bedrock_model_id)
        key = s.anthropic_api_key.get_secret_value()
        if not key:
            raise RuntimeError("Set FARO_AI_ANTHROPIC_API_KEY. / Configurá FARO_AI_ANTHROPIC_API_KEY.")
        return AnthropicChat(anthropic.AsyncAnthropic(api_key=key, timeout=s.timeout_seconds), s.anthropic_model)

    # Anthropic has no embeddings endpoint: embeddings are local (Ollama) unless the fake provider is on. / Anthropic no tiene embeddings: son locales.
    embedder: Embedder = FakeEmbedder(s.embedding_dimensions) if s.provider == Provider.FAKE else OllamaEmbedder(ollama, s.ollama_embedding_model)
    chat: ChatModel = model_for(s.provider)
    if s.fallback_provider and s.fallback_provider != s.provider:
        chat = FallbackChat(chat, model_for(s.fallback_provider))  # UC-141
    store: PolicyStore
    checkpointer: Any
    if s.vector_dsn:
        pg = await PgVectorStore.create(s.vector_dsn, s.embedding_dimensions)
        closers.append(pg)
        store = pg
        saver_pool = AsyncConnectionPool(s.vector_dsn, kwargs={"autocommit": True, "prepare_threshold": 0, "row_factory": dict_row}, open=False)
        await saver_pool.open()
        closers.append(saver_pool)
        checkpointer = AsyncPostgresSaver(saver_pool)  # type: ignore[arg-type]
        await checkpointer.setup()
    else:
        store = InMemoryStore()
        checkpointer = InMemorySaver()
    api = httpx.AsyncClient(base_url=s.api_base_url, timeout=15)
    closers.append(api)
    mcp_url = s.mcp_url or f"{s.api_base_url.rstrip('/')}/mcp"
    agent = AgentService(chat, lambda authorization: McpGateway(mcp_url, authorization, s.timeout_seconds), checkpointer, s, s.provider.value)
    return Services(Assistant(chat, embedder, store, s, s.provider.value), store, api, agent), closers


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
            await (c.aclose() if hasattr(c, "aclose") else c.close())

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

    @app.exception_handler(NotFoundError)
    async def _not_found(_: Request, e: NotFoundError) -> JSONResponse:
        return problem(404, "Not found", str(e), "not-found")

    @app.exception_handler(BudgetExceededError)
    async def _budget(_: Request, e: BudgetExceededError) -> JSONResponse:
        return problem(429, "Budget exceeded", str(e), "budget-exceeded")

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

    @app.post(
        "/v1/tenants/{tenant_id}/assistant/ask/stream",
        operation_id="askAssistantStream",
        response_class=StreamingResponse,
        responses={200: {"content": {"text/event-stream": {}}}, 400: {"model": Problem}, 401: {"model": Problem}, 503: {"model": Problem}},
        dependencies=[Depends(require_service_key)],
        summary="Ask and receive the validated answer as Server-Sent Events / Preguntar y recibir la respuesta validada como Server-Sent Events",
    )
    async def ask_stream(
        tenant_id: UUID,
        body: AskRequest,
        request: Request,
        authorization: Annotated[str, Header(description="The user's own bearer token / El token del usuario")] = "",
    ) -> StreamingResponse:
        s = svc(request)
        tenant = str(tenant_id)
        tool = availability_tool(s.api, tenant, authorization or None)
        # Errors become problem+json before the first byte is sent. / Los errores salen como problem+json antes del primer byte.
        result = await s.assistant.ask(tenant, body.question, body.today, body.policies, tool)
        return StreamingResponse(stream_answer(result), media_type="text/event-stream", headers={"Cache-Control": "no-cache", "X-Accel-Buffering": "no"})

    agent_errors: dict[int | str, dict[str, Any]] = {
        400: {"model": Problem},
        401: {"model": Problem},
        404: {"model": Problem},
        429: {"model": Problem},
        503: {"model": Problem},
    }
    authorization_header = Header(
        description="The user's own bearer token, used for the run and never stored / El token del usuario, usado en la corrida y nunca guardado"
    )

    @app.post(
        "/v1/tenants/{tenant_id}/agent/runs",
        operation_id="startAgent",
        response_model=AgentResponse,
        responses=agent_errors,
        dependencies=[Depends(require_service_key)],
        summary="Start a booking run: it ends or pauses until a person approves / Empezar una corrida de reserva: termina o espera la aprobación",
    )
    async def start_agent(
        tenant_id: UUID, body: AgentStartRequest, request: Request, authorization: Annotated[str, authorization_header] = ""
    ) -> AgentResponse:
        return await svc(request).agent.start(str(tenant_id), body.user_id, authorization or None, body.request, body.today)

    @app.post(
        "/v1/tenants/{tenant_id}/agent/runs/{thread_id}/decision",
        operation_id="decideAgent",
        response_model=AgentResponse,
        responses=agent_errors,
        dependencies=[Depends(require_service_key)],
        summary="Approve or reject the proposal of a paused run / Aprobar o rechazar la propuesta de una corrida en pausa",
    )
    async def decide_agent(
        tenant_id: UUID, thread_id: str, body: AgentDecisionRequest, request: Request, authorization: Annotated[str, authorization_header] = ""
    ) -> AgentResponse:
        return await svc(request).agent.decide(str(tenant_id), body.user_id, authorization or None, thread_id, body.approve)

    return app


def _nullable_refs_as_one_of(node: Any) -> None:
    """Pydantic writes an optional reference as anyOf [ref, null]; NSwag only reads it as a nullable reference when it is oneOf, otherwise it invents an empty class. / Pydantic escribe una referencia opcional como anyOf; NSwag la lee como nullable solo con oneOf."""
    if isinstance(node, dict):
        options = node.get("anyOf")
        if isinstance(options, list) and any(o == {"type": "null"} for o in options):
            node["oneOf"] = node.pop("anyOf")
        for value in node.values():
            _nullable_refs_as_one_of(value)
    elif isinstance(node, list):
        for item in node:
            _nullable_refs_as_one_of(item)


def openapi_json() -> str:
    """Deterministic OpenAPI document, committed as openapi.json; the .NET client is generated from it. / Documento OpenAPI determinista; el cliente .NET se genera desde él."""
    doc = create_app(Settings(service_key="x" * 16), services=None).openapi()
    _nullable_refs_as_one_of(doc)
    return json.dumps(doc, indent=2, ensure_ascii=False, sort_keys=True) + "\n"


if __name__ == "__main__":  # python -m faro_ai.main > openapi.json
    sys.stdout.write(openapi_json())
