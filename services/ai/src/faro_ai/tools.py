"""The agent tool (UC-124): read-only availability, read from the .NET API with the user's own token, so the API still decides what the tenant may see (BR-61).
La herramienta del agente: disponibilidad de solo lectura, leída de la API .NET con el token del propio usuario."""

from datetime import date, datetime
from typing import Any
from zoneinfo import ZoneInfo

import httpx

from faro_ai.chat import Tool
from faro_ai.models import UnavailableError

TOOL_SOURCE = "tool:check_availability"
_SPACE_TYPES = ("MeetingRoom", "PrivateOffice", "PhoneBooth")
_PARAMETERS: dict[str, Any] = {
    "type": "object",
    "properties": {
        "date": {"type": "string", "description": "Local date, yyyy-MM-dd"},
        "durationMinutes": {"type": "integer", "description": "Duration in minutes (30 to 480)"},
    },
    "required": ["date", "durationMinutes"],
}


def format_availability(day: date, minutes: int, space_type: str, spaces: list[dict[str, Any]]) -> str:
    lines: list[str] = []
    for space in spaces[:10]:
        zone = ZoneInfo(space["timeZone"])
        slots = [
            f"{datetime.fromisoformat(s['start']).astimezone(zone):%H:%M}-{datetime.fromisoformat(s['end']).astimezone(zone):%H:%M}" for s in space["slots"][:4]
        ]
        head = f"{space['spaceName']} ({space_type}) el {day:%Y-%m-%d}: {len(space['slots'])} franjas libres de {minutes} min"
        lines.append(head + (f", por ejemplo {', '.join(slots)}.\n" if space["slots"] else ".\n"))
    return "".join(lines)


def availability_tool(client: httpx.AsyncClient, tenant_id: str, authorization: str | None) -> Tool:
    """The tenant and the token are closed over here: the model cannot pass another one (UC-124, NFR-57). / El tenant y el token quedan fijados acá."""

    async def handler(args: dict[str, Any]) -> str:
        try:
            day = date.fromisoformat(str(args.get("date", "")))
            minutes = max(30, min(480, int(args.get("durationMinutes", 60))))
        except ValueError, TypeError:
            return "Fecha inválida: usa el formato AAAA-MM-DD."
        headers = {"Authorization": authorization} if authorization else {}
        out = ""
        for space_type in _SPACE_TYPES:
            response = await client.get(
                f"/api/v1/tenants/{tenant_id}/availability",
                params={"date": day.isoformat(), "type": space_type, "durationMinutes": minutes},
                headers=headers,
            )
            if response.status_code in (401, 403):
                raise UnavailableError("The API refused the availability query. / La API rechazó la consulta de disponibilidad.")
            response.raise_for_status()
            out += format_availability(day, minutes, space_type, response.json()["spaces"])
        return out or "No hay espacios con franjas libres para esa fecha."

    return Tool(
        "check_availability",
        "Lists the free slots of the spaces on a local date (yyyy-MM-dd) for a duration in minutes. Read only.",
        _PARAMETERS,
        handler,
    )
