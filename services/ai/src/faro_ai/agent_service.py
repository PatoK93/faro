"""Runs and resumes agent threads (UC-135, UC-137). A thread belongs to the tenant and the user that started it; a thread that is unknown, expired, finished or somebody else's is the same 404.
The user's token is used for the run and is never written to the checkpoint. / Corre y reanuda hilos del agente: un hilo es del tenant y del usuario que lo empezó; el token no se guarda en el punto de control."""

import asyncio
import time
import uuid
from collections.abc import Callable
from datetime import UTC, date, datetime, timedelta
from typing import Any

import anthropic
import httpx
import psycopg
from langgraph.types import Command

from faro_ai import telemetry
from faro_ai.agent import AgentDeps, build_graph
from faro_ai.chat import ChatModel
from faro_ai.config import Settings
from faro_ai.gateway import BookingGateway
from faro_ai.models import AgentBooking, AgentProposal, AgentResponse, NotFoundError, UnavailableError
from faro_ai.safety import TokenBudget, clean_text, redact

GatewayFactory = Callable[[str | None], BookingGateway]


class AgentService:
    def __init__(
        self, chat: ChatModel, gateway_factory: GatewayFactory, checkpointer: Any, settings: Settings, provider: str, now: Callable[[], datetime] | None = None
    ) -> None:
        self._chat = chat
        self._gateways = gateway_factory
        self._checkpointer = checkpointer
        self._s = settings
        self._provider = provider
        self._budget = TokenBudget(settings.token_budget_per_hour)
        self._now = now or (lambda: datetime.now(UTC))

    def _graph(self, authorization: str | None, thread_id: str) -> tuple[Any, AgentDeps]:
        deps = AgentDeps(self._chat, self._gateways(authorization), self._s, self._provider, self._budget, thread_id)
        return build_graph(deps, self._checkpointer), deps

    async def start(self, tenant_id: str, owner: str, authorization: str | None, request: str, today: date) -> AgentResponse:
        text = clean_text(request, self._s.max_question_chars)
        thread_id = uuid.uuid4().hex
        initial = {"tenant_id": tenant_id, "owner": owner, "created_at": self._now().isoformat(), "request": text, "today": today.isoformat(), "attempt": 0}
        graph, deps = self._graph(authorization, thread_id)
        return await self._run(graph, deps, thread_id, initial)

    async def decide(self, tenant_id: str, owner: str, authorization: str | None, thread_id: str, approve: bool) -> AgentResponse:
        graph, deps = self._graph(authorization, thread_id)
        config = {"configurable": {"thread_id": thread_id}}
        try:
            snapshot = await graph.aget_state(config)
        except (psycopg.Error, OSError) as e:
            raise UnavailableError("The checkpoint store failed. / El almacén de puntos de control falló.") from e
        values = snapshot.values
        pending = bool(snapshot.next) and values.get("status") != "completed"
        fresh = bool(values) and self._now() - datetime.fromisoformat(values["created_at"]) <= timedelta(minutes=self._s.agent_thread_ttl_minutes)
        if not (pending and fresh and values.get("tenant_id") == tenant_id and values.get("owner") == owner):
            raise NotFoundError("The thread does not exist or is not open. / El hilo no existe o no está abierto.")
        return await self._run(graph, deps, thread_id, Command(resume={"approve": approve}))

    async def _run(self, graph: Any, deps: AgentDeps, thread_id: str, payload: Any) -> AgentResponse:
        started = time.perf_counter()
        outcome = "error"
        with telemetry.tracer.start_as_current_span("faro.ai.agent") as span:
            span.set_attribute("gen_ai.operation.name", "invoke_agent")
            span.set_attribute("gen_ai.provider.name", self._provider)
            try:
                async with asyncio.timeout(self._s.timeout_seconds * 2):
                    state = await graph.ainvoke(payload, {"configurable": {"thread_id": thread_id}})
                response = self._response(thread_id, state)
                outcome = "awaiting_approval" if response.status == "awaitingApproval" else ("booked" if response.booking else "completed")
                return response
            except TimeoutError as e:
                outcome = "unavailable"
                raise UnavailableError("The agent did not finish in time. / El agente no terminó a tiempo.") from e
            except (httpx.HTTPError, OSError, psycopg.Error, anthropic.APIError) as e:
                outcome = "unavailable"
                raise UnavailableError("The model provider failed. / El proveedor del modelo falló.") from e
            finally:
                span.set_attribute("faro.ai.cost_usd", deps.cost_usd)
                telemetry.agent_cost.record(deps.cost_usd, {"provider": self._provider})
                telemetry.agent_runs.add(1, {"outcome": outcome, "provider": self._provider})
                telemetry.duration.record(time.perf_counter() - started, {"provider": self._provider, "outcome": f"agent_{outcome}"})

    @staticmethod
    def _response(thread_id: str, state: dict[str, Any]) -> AgentResponse:
        interrupts = state.get("__interrupt__")
        if interrupts:
            proposal = interrupts[0].value["proposal"]
            adjusted = " (el horario pedido no estaba libre: es el más cercano)" if proposal["adjusted"] else ""
            answer = f"Te propongo {proposal['spaceName']} para {proposal['attendees']} persona(s){adjusted}. ¿Aprobás la reserva?"
            return AgentResponse(thread_id=thread_id, status="awaitingApproval", answer=answer, proposal=AgentProposal.model_validate(proposal))
        booking = AgentBooking.model_validate(state["booking"]) if state.get("booking") else None
        return AgentResponse(
            thread_id=thread_id, status="completed", answer=redact(state.get("answer", "")), booking=booking, handoff=bool(state.get("handoff"))
        )
