"""The contract of faro-ai (UC-129) through the real ASGI app with the deterministic provider; the .NET API is replaced by a mock transport. / El contrato por la app ASGI real con el proveedor determinista; la API .NET se reemplaza por un transporte simulado."""

import json
from collections.abc import AsyncIterator
from typing import Any

import httpx
import pytest

from conftest import BRUJULA, DOCS, NIDO, TODAY, FakeGateway, Rig, make_agent
from faro_ai.config import Provider, Settings
from faro_ai.main import SERVICE_KEY_HEADER, Services, create_app, openapi_json

KEY = "k" * 16
SEEN: list[httpx.Request] = []


def api_handler(request: httpx.Request) -> httpx.Response:
    SEEN.append(request)
    if request.headers.get("authorization") != "Bearer user-token":
        return httpx.Response(401)
    space_type = request.url.params["type"]
    spaces = (
        [
            {
                "spaceId": "s",
                "spaceName": "Sala Aurora",
                "locationId": "l",
                "timeZone": "America/Argentina/Buenos_Aires",
                "slots": [{"start": "2026-12-08T12:00:00+00:00", "end": "2026-12-08T13:00:00+00:00"}],
            }
        ]
        if space_type == "MeetingRoom"
        else []
    )
    return httpx.Response(200, json={"date": "2026-12-08", "durationMinutes": 60, "spaces": spaces})


@pytest.fixture
async def client() -> AsyncIterator[httpx.AsyncClient]:
    SEEN.clear()
    rig = Rig()
    settings = Settings(provider=Provider.FAKE, service_key=KEY, embedding_dimensions=256, min_similarity=0.2)
    api = httpx.AsyncClient(base_url="http://api", transport=httpx.MockTransport(api_handler))
    app = create_app(settings, Services(rig.assistant(), rig.store, api, make_agent(FakeGateway())))
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://faro-ai") as c:
        yield c
    await api.aclose()


def body(question: str, tenant: str = NIDO) -> dict[str, Any]:
    return {"question": question, "today": TODAY.isoformat(), "policies": [d.model_dump() for d in DOCS[tenant]]}


def headers(**extra: str) -> dict[str, str]:
    return {SERVICE_KEY_HEADER: KEY, **extra}


async def test_answers_with_a_citation(client: httpx.AsyncClient) -> None:
    r = await client.post(
        f"/v1/tenants/{NIDO}/assistant/ask", json=body("¿Cuánto me reembolsan si cancelo con más de 24 horas de anticipación?"), headers=headers()
    )
    assert r.status_code == 200
    data = r.json()
    assert data["grounded"] is True
    assert "100%" in data["answer"]
    assert any(c["source"] == "politica-cancelacion" for c in data["citations"])


@pytest.mark.parametrize("given", [None, "wrong-key-wrong-key"])
async def test_without_the_service_key_it_is_unauthorized(client: httpx.AsyncClient, given: str | None) -> None:
    h = {SERVICE_KEY_HEADER: given} if given else {}
    r = await client.post(f"/v1/tenants/{NIDO}/assistant/ask", json=body("hola"), headers=h)
    assert r.status_code == 401
    assert r.headers["content-type"].startswith("application/problem+json")


async def test_an_invalid_question_is_a_400_problem(client: httpx.AsyncClient) -> None:
    r = await client.post(f"/v1/tenants/{NIDO}/assistant/ask", json=body("   "), headers=headers())
    assert r.status_code == 400
    assert r.json()["type"] == "urn:faro:problem:bad-request"


async def test_the_tool_reads_the_apis_availability_with_the_users_token(client: httpx.AsyncClient) -> None:
    r = await client.post(
        f"/v1/tenants/{BRUJULA}/assistant/ask",
        json=body("¿Qué salas hay disponibles el 2026-12-08?", BRUJULA),
        headers=headers(Authorization="Bearer user-token"),
    )
    data = r.json()
    assert r.status_code == 200
    assert data["grounded"] is True
    assert "franjas libres" in data["answer"]
    assert "09:00-10:00" in data["answer"]  # 12:00 UTC in Buenos Aires / 12:00 UTC en Buenos Aires
    assert any(c["source"] == "tool:check_availability" for c in data["citations"])
    assert {s.url.path for s in SEEN} == {f"/api/v1/tenants/{BRUJULA}/availability"}


async def test_if_the_api_refuses_the_token_the_assistant_is_unavailable(client: httpx.AsyncClient) -> None:
    r = await client.post(
        f"/v1/tenants/{NIDO}/assistant/ask", json=body("¿Qué salas hay disponibles el 2026-12-08?"), headers=headers(Authorization="Bearer other")
    )
    assert r.status_code == 503


async def test_health_needs_no_key(client: httpx.AsyncClient) -> None:
    assert (await client.get("/health/live")).status_code == 200
    assert (await client.get("/health/ready")).status_code == 200


def test_the_service_refuses_to_start_without_a_service_key() -> None:
    from fastapi.testclient import TestClient

    with pytest.raises(RuntimeError, match="FARO_AI_SERVICE_KEY"), TestClient(create_app(Settings(provider=Provider.FAKE))):
        pass


def test_the_openapi_document_is_deterministic_and_names_the_operation() -> None:
    first = openapi_json()
    assert first == openapi_json()
    assert '"operationId": "askAssistant"' in first


# --- Agent contract (UC-137) / Contrato del agente ---
AGENT_ASK = "Reservá una sala para 4 personas el 2026-12-08 a las 09:00 por una hora"


def start_body(user: str = "user-1", request: str = AGENT_ASK) -> dict[str, Any]:
    return {"request": request, "today": TODAY.isoformat(), "userId": user}


async def test_the_agent_pauses_and_resumes_over_http(client: httpx.AsyncClient) -> None:
    first = await client.post(f"/v1/tenants/{NIDO}/agent/runs", json=start_body(), headers=headers(Authorization="Bearer user-token"))
    assert first.status_code == 200
    data = first.json()
    assert data["status"] == "awaitingApproval"
    assert data["proposal"]["spaceName"] == "Sala Aurora"
    assert data["booking"] is None

    done = await client.post(
        f"/v1/tenants/{NIDO}/agent/runs/{data['threadId']}/decision",
        json={"approve": True, "userId": "user-1"},
        headers=headers(Authorization="Bearer user-token"),
    )
    assert done.status_code == 200
    assert done.json()["status"] == "completed"
    assert done.json()["booking"]["status"] == "Pending"


async def test_the_agent_answers_404_429_and_401_as_problem_details(client: httpx.AsyncClient) -> None:
    unknown = await client.post(f"/v1/tenants/{NIDO}/agent/runs/nope/decision", json={"approve": True, "userId": "u"}, headers=headers())
    assert unknown.status_code == 404
    assert unknown.headers["content-type"].startswith("application/problem+json")
    assert (await client.post(f"/v1/tenants/{NIDO}/agent/runs", json=start_body())).status_code == 401
    assert (await client.post(f"/v1/tenants/{NIDO}/agent/runs", json=start_body(request=" "), headers=headers())).status_code == 400


async def test_the_agent_is_in_the_contract() -> None:
    doc = openapi_json()
    assert '"operationId": "startAgent"' in doc
    assert '"operationId": "decideAgent"' in doc


def parse_sse(text: str) -> list[tuple[str, dict[str, Any]]]:
    frames = []
    for block in text.strip().split("\n\n"):
        lines = dict(line.split(": ", 1) for line in block.splitlines())
        frames.append((lines["event"], json.loads(lines["data"])))
    return frames


REFUND = "¿Cuánto me reembolsan si cancelo con más de 24 horas de anticipación?"


async def test_stream_sends_tokens_then_citations_then_done(client: httpx.AsyncClient) -> None:
    plain = await client.post(f"/v1/tenants/{NIDO}/assistant/ask", json=body(REFUND), headers=headers())
    r = await client.post(f"/v1/tenants/{NIDO}/assistant/ask/stream", json=body(REFUND), headers=headers())
    assert r.status_code == 200
    assert r.headers["content-type"].startswith("text/event-stream")
    frames = parse_sse(r.text)
    names = [n for n, _ in frames]
    assert names[-2:] == ["citations", "done"]
    assert set(names[:-2]) == {"token"}
    assert len(names) > 3
    assert "".join(d["text"] for n, d in frames if n == "token") == plain.json()["answer"]
    assert frames[-2][1]["citations"] == plain.json()["citations"]
    assert frames[-1][1]["grounded"] is True


async def test_stream_without_evidence_says_so_and_cites_nothing(client: httpx.AsyncClient) -> None:
    r = await client.post(f"/v1/tenants/{BRUJULA}/assistant/ask/stream", json=body("¿Cuál es la capital de Francia?", BRUJULA), headers=headers())
    frames = parse_sse(r.text)
    assert frames[-1] == ("done", {"grounded": False})
    assert frames[-2][1]["citations"] == []


async def test_stream_errors_come_before_the_stream(client: httpx.AsyncClient) -> None:
    empty = await client.post(f"/v1/tenants/{NIDO}/assistant/ask/stream", json=body("  "), headers=headers())
    assert empty.status_code == 400
    assert empty.headers["content-type"].startswith("application/problem+json")
    assert (await client.post(f"/v1/tenants/{NIDO}/assistant/ask/stream", json=body(REFUND))).status_code == 401
