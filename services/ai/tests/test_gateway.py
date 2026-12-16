"""UC-135, UC-136: the MCP client against a real MCP server (the SDK's own, in this process) over Streamable HTTP: protocol, token and tool errors, with no mock of the transport.
El cliente MCP contra un servidor MCP real (el del propio SDK, en este proceso) por HTTP: protocolo, token y errores de herramienta."""

import asyncio
import socket
from collections.abc import AsyncIterator
from contextlib import closing
from datetime import date, datetime
from typing import Any
from uuid import UUID

import pytest
import uvicorn
from mcp.server.mcpserver import MCPServer
from mcp.server.mcpserver.exceptions import ToolError as ServerToolError
from starlette.middleware.base import BaseHTTPMiddleware, RequestResponseEndpoint
from starlette.requests import Request
from starlette.responses import Response

from faro_ai.gateway import McpGateway, ToolError

SEEN_AUTH: list[str | None] = []
SPACE = "00000000-0000-0000-0000-000000000001"


def build_server() -> MCPServer:
    mcp = MCPServer("faro-test")

    @mcp.tool()
    def check_availability(date: str, durationMinutes: int, type: str) -> dict[str, Any]:
        return {
            "date": date,
            "durationMinutes": durationMinutes,
            "spaces": [
                {
                    "spaceId": SPACE,
                    "spaceName": "Sala Aurora",
                    "timeZone": "America/Argentina/Buenos_Aires",
                    "slots": [{"start": "2026-12-08T12:00:00+00:00", "end": "2026-12-08T13:00:00+00:00"}],
                }
            ],
        }

    @mcp.tool()
    def create_booking(spaceId: str, start: str, end: str, attendees: int, idempotencyKey: str) -> dict[str, Any]:
        if attendees > 6:
            raise ServerToolError("La sala no tiene capacidad para tantas personas.")
        return {"bookingId": "00000000-0000-0000-0000-0000000000aa", "status": "Pending", "start": start, "end": end, "replayed": False}

    return mcp


class Capture(BaseHTTPMiddleware):
    async def dispatch(self, request: Request, call_next: RequestResponseEndpoint) -> Response:
        SEEN_AUTH.append(request.headers.get("authorization"))
        return await call_next(request)


@pytest.fixture
async def mcp_url() -> AsyncIterator[str]:
    SEEN_AUTH.clear()
    with closing(socket.socket()) as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]
    app = build_server().streamable_http_app(stateless_http=True, json_response=True)
    app.add_middleware(Capture)
    server = uvicorn.Server(uvicorn.Config(app, host="127.0.0.1", port=port, log_level="warning"))
    task = asyncio.create_task(server.serve())
    for _ in range(100):
        if server.started:
            break
        await asyncio.sleep(0.05)
    yield f"http://127.0.0.1:{port}/mcp"
    server.should_exit = True
    await task


async def test_it_reads_availability_and_sends_the_users_token(mcp_url: str) -> None:
    spaces = await McpGateway(mcp_url, "Bearer user-token").check_availability(date(2026, 12, 8), 60, "MeetingRoom")
    assert [(s.name, s.space_id) for s in spaces] == [("Sala Aurora", UUID(SPACE))]
    assert spaces[0].slots == [(datetime.fromisoformat("2026-12-08T12:00:00+00:00"), datetime.fromisoformat("2026-12-08T13:00:00+00:00"))]
    assert SEEN_AUTH
    assert set(SEEN_AUTH) == {"Bearer user-token"}


async def test_it_books_and_a_tool_error_comes_back_as_a_tool_error(mcp_url: str) -> None:
    gateway = McpGateway(mcp_url, "Bearer user-token")
    start, end = datetime.fromisoformat("2026-12-08T12:00:00+00:00"), datetime.fromisoformat("2026-12-08T13:00:00+00:00")
    booked = await gateway.create_booking(UUID(SPACE), start, end, 2, "agent-1")
    assert (booked.status, booked.replayed) == ("Pending", False)
    with pytest.raises(ToolError, match="capacidad"):
        await gateway.create_booking(UUID(SPACE), start, end, 50, "agent-2")
