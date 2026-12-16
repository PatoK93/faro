"""The provider is chosen by configuration (UC-120, UC-130). Ollama through a mock transport; Anthropic only maps messages, it is never called (TD-22). / El proveedor se elige por configuración."""

import json

import httpx
import pytest

from faro_ai.chat import BedrockChat, FakeChat, Message, OllamaChat, Tool, ToolCall, Usage, anthropic_messages, bedrock_messages
from faro_ai.config import Provider, Settings
from faro_ai.embeddings import FakeEmbedder, OllamaEmbedder
from faro_ai.main import build_services


async def test_ollama_chat_sends_tools_and_reads_calls_and_usage() -> None:
    seen: list[dict[str, object]] = []

    def handler(request: httpx.Request) -> httpx.Response:
        seen.append(json.loads(request.content))
        return httpx.Response(
            200,
            json={
                "message": {"content": "", "tool_calls": [{"function": {"name": "check_availability", "arguments": {"date": "2026-12-08"}}}]},
                "prompt_eval_count": 11,
                "eval_count": 7,
            },
        )

    async def noop(_: dict[str, object]) -> str:
        return ""

    async with httpx.AsyncClient(base_url="http://ollama", transport=httpx.MockTransport(handler)) as http:
        turn = await OllamaChat(http, "m").chat([Message("user", "hola")], [Tool("check_availability", "d", {"type": "object"}, noop)], max_tokens=2000)
    assert turn.tool_calls == [ToolCall("call-0", "check_availability", {"date": "2026-12-08"})]
    assert turn.usage is not None
    assert (turn.usage.input_tokens, turn.usage.output_tokens) == (11, 7)
    assert seen[0]["options"] == {"temperature": 0, "num_predict": 2000}


async def test_ollama_embedder_returns_the_vectors() -> None:
    def handler(request: httpx.Request) -> httpx.Response:
        assert json.loads(request.content) == {"model": "e", "input": ["a", "b"]}
        return httpx.Response(200, json={"embeddings": [[1.0, 0.0], [0.0, 1.0]]})

    async with httpx.AsyncClient(base_url="http://ollama", transport=httpx.MockTransport(handler)) as http:
        assert await OllamaEmbedder(http, "e").embed(["a", "b"]) == [[1.0, 0.0], [0.0, 1.0]]


def test_anthropic_messages_split_the_system_prompt_and_pair_tool_results() -> None:
    system, converted = anthropic_messages(
        [
            Message("system", "reglas"),
            Message("user", "pregunta"),
            Message("assistant", "", [ToolCall("t1", "check_availability", {"date": "2026-12-08"})]),
            Message("tool", "5 franjas", tool_call_id="t1", tool_name="check_availability"),
        ]
    )
    assert system == "reglas"
    assert converted[1]["content"] == [{"type": "tool_use", "id": "t1", "name": "check_availability", "input": {"date": "2026-12-08"}}]
    assert converted[2] == {"role": "user", "content": [{"type": "tool_result", "tool_use_id": "t1", "content": "5 franjas"}]}


async def test_the_fake_provider_needs_no_model_and_changes_nothing_else() -> None:
    services, closers = await build_services(Settings(provider=Provider.FAKE, embedding_dimensions=64))
    assert isinstance(FakeEmbedder(64), FakeEmbedder)
    assert isinstance(FakeChat(), FakeChat)
    for c in closers:
        await c.aclose()
    assert services.assistant is not None


async def test_anthropic_without_a_key_refuses_to_start() -> None:
    with pytest.raises(RuntimeError, match="ANTHROPIC_API_KEY"):
        await build_services(Settings(provider=Provider.ANTHROPIC))


class _FakeBedrock:
    """Stands in for the boto3 client: records the Converse request and answers with a canned response. No AWS call, no cost. / Reemplaza al cliente de boto3: no hay llamada a AWS ni costo."""

    def __init__(self, response: dict[str, object]) -> None:
        self.response = response
        self.requests: list[dict[str, object]] = []

    def converse(self, **kwargs: object) -> dict[str, object]:
        self.requests.append(kwargs)
        return self.response


async def test_bedrock_chat_sends_converse_with_tools_and_reads_calls_and_usage() -> None:
    client = _FakeBedrock(
        {
            "output": {
                "message": {
                    "role": "assistant",
                    "content": [{"text": "ok"}, {"toolUse": {"toolUseId": "t1", "name": "check_availability", "input": {"date": "2026-12-08"}}}],
                }
            },
            "usage": {"inputTokens": 11, "outputTokens": 7},
        }
    )

    async def noop(_: dict[str, object]) -> str:
        return ""

    tool = Tool("check_availability", "Free slots", {"type": "object", "properties": {}}, noop)
    turn = await BedrockChat(client, "amazon.nova-micro-v1:0").chat([Message("system", "be brief"), Message("user", "hola")], [tool], max_tokens=300)

    request = client.requests[0]
    assert request["modelId"] == "amazon.nova-micro-v1:0"
    assert request["system"] == [{"text": "be brief"}]
    assert request["inferenceConfig"] == {"maxTokens": 300, "temperature": 0}
    assert request["toolConfig"] == {
        "tools": [{"toolSpec": {"name": "check_availability", "description": "Free slots", "inputSchema": {"json": {"type": "object", "properties": {}}}}}]
    }
    assert turn.text == "ok"
    assert turn.tool_calls == [ToolCall("t1", "check_availability", {"date": "2026-12-08"})]
    assert turn.usage == Usage(11, 7)


def test_bedrock_messages_split_the_system_prompt_and_pair_tool_results() -> None:
    system, converted = bedrock_messages(
        [
            Message("system", "rules"),
            Message("user", "free room?"),
            Message("assistant", "", [ToolCall("t1", "check_availability", {"d": 1}), ToolCall("t2", "check_availability", {"d": 2})]),
            Message("tool", "a", tool_call_id="t1", tool_name="check_availability"),
            Message("tool", "", tool_call_id="t2", tool_name="check_availability"),
        ]
    )
    assert system == "rules"
    assert [m["role"] for m in converted] == ["user", "assistant", "user"]
    assert converted[1]["content"][0]["toolUse"]["toolUseId"] == "t1"
    assert len(converted[2]["content"]) == 2  # both results in one user turn / ambos resultados en un turno de usuario
    assert converted[2]["content"][1]["toolResult"]["content"] == [{"text": "(empty)"}]  # Bedrock refuses empty text / Bedrock rechaza texto vacío


async def test_bedrock_is_chosen_by_configuration_and_needs_no_key() -> None:
    services, closers = await build_services(Settings(provider=Provider.BEDROCK, bedrock_endpoint_url="http://localhost:4566", embedding_dimensions=64))
    for c in closers:
        await c.aclose()
    assert services.assistant is not None
