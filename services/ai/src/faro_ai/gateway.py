"""Faro's tools as the agent sees them (UC-135, UC-136): an MCP client over Streamable HTTP to the .NET API's /mcp. Each run opens its own session with the user's own token,
so the API still decides tenant and member (BR-60, BR-61); faro-ai never stores the token.
Las herramientas de Faro como las ve el agente: cliente MCP por HTTP hacia /mcp de la API .NET, con el token del propio usuario."""

import json
from dataclasses import dataclass
from datetime import date, datetime
from typing import Any, Protocol
from uuid import UUID

from mcp import ClientSession
from mcp.client.streamable_http import create_mcp_http_client, streamable_http_client  # type: ignore[attr-defined]
from opentelemetry import propagate

from faro_ai import telemetry

SPACE_TYPES = ("MeetingRoom", "PrivateOffice", "PhoneBooth")


class ToolError(Exception):
    """The API refused the tool call (rules, rights, conflict): the text is safe to show. / La API rechazó la llamada: el texto se puede mostrar."""


@dataclass(frozen=True)
class SpaceSlots:
    space_id: UUID
    name: str
    time_zone: str
    slots: list[tuple[datetime, datetime]]


@dataclass(frozen=True)
class BookingResult:
    booking_id: UUID
    status: str
    start: datetime
    end: datetime
    replayed: bool


class BookingGateway(Protocol):
    async def check_availability(self, day: date, minutes: int, space_type: str) -> list[SpaceSlots]: ...

    async def create_booking(self, space_id: UUID, start: datetime, end: datetime, attendees: int, idempotency_key: str) -> BookingResult: ...


def parse_availability(data: dict[str, Any]) -> list[SpaceSlots]:
    return [
        SpaceSlots(
            UUID(s["spaceId"]),
            s["spaceName"],
            s["timeZone"],
            [(datetime.fromisoformat(x["start"]), datetime.fromisoformat(x["end"])) for x in s["slots"]],
        )
        for s in data.get("spaces", [])
    ]


def parse_booking(data: dict[str, Any]) -> BookingResult:
    return BookingResult(
        UUID(data["bookingId"]), data["status"], datetime.fromisoformat(data["start"]), datetime.fromisoformat(data["end"]), bool(data["replayed"])
    )


class McpGateway:
    """One short MCP session per call: simple and stateless, like the server. / Una sesión MCP corta por llamada: sin estado, como el servidor."""

    def __init__(self, url: str, authorization: str | None, timeout: float = 30) -> None:
        self._url = url
        self._headers = {"Authorization": authorization} if authorization else {}
        self._timeout = timeout

    async def _call(self, tool: str, arguments: dict[str, Any]) -> dict[str, Any]:
        # One span per tool call; its trace context travels to the API in traceparent, so the API's spans hang from it (UC-140). Arguments are not recorded: they may carry personal data. / Un span por llamada; el contexto viaja en traceparent. Los argumentos no se registran.
        with telemetry.tracer.start_as_current_span(f"mcp {tool}") as span:
            span.set_attribute("gen_ai.tool.name", tool)
            headers = dict(self._headers)
            propagate.inject(headers)
            async with (
                create_mcp_http_client(headers=headers) as http,
                streamable_http_client(self._url, http_client=http) as (read, write),
                ClientSession(read, write, read_timeout_seconds=self._timeout) as session,
            ):
                await session.initialize()
                result = await session.call_tool(tool, arguments)
        if getattr(result, "is_error", False):
            text = " ".join(getattr(c, "text", "") for c in getattr(result, "content", []))
            raise ToolError(text or "The tool failed. / La herramienta falló.")
        structured = getattr(result, "structured_content", None)
        if isinstance(structured, dict):
            return structured
        text = "".join(getattr(c, "text", "") for c in getattr(result, "content", []))
        loaded = json.loads(text)
        if not isinstance(loaded, dict):
            raise ToolError("Unexpected tool result. / Resultado inesperado de la herramienta.")
        return loaded

    async def check_availability(self, day: date, minutes: int, space_type: str) -> list[SpaceSlots]:
        return parse_availability(await self._call("check_availability", {"date": day.isoformat(), "durationMinutes": minutes, "type": space_type}))

    async def create_booking(self, space_id: UUID, start: datetime, end: datetime, attendees: int, idempotency_key: str) -> BookingResult:
        args = {"spaceId": str(space_id), "start": start.isoformat(), "end": end.isoformat(), "attendees": attendees, "idempotencyKey": idempotency_key}
        return parse_booking(await self._call("create_booking", args))
