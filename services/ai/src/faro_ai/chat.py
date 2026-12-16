"""The model behind one interface (UC-120): Fake for tests and CI, Ollama (default, local), Anthropic and Amazon Bedrock (registered, never called in tests).
El modelo detrás de una interfaz: Fake para tests y CI, Ollama (local, por defecto), Anthropic y Amazon Bedrock (registrados, nunca se llaman en tests)."""

import asyncio
import json
import re
from collections.abc import Awaitable, Callable
from dataclasses import dataclass, field
from datetime import date, timedelta
from typing import Any, Literal, Protocol

import anthropic
import boto3
import httpx
from botocore.config import Config as BotoConfig
from botocore.exceptions import BotoCoreError, ClientError

from faro_ai.embeddings import words

# Everything that means "the model provider failed": callers turn it into one clean error (UC-141). / Todo lo que significa «falló el proveedor del modelo».
MODEL_ERRORS = (httpx.HTTPError, OSError, anthropic.APIError, BotoCoreError, ClientError)

Role = Literal["system", "user", "assistant", "tool"]


@dataclass(frozen=True)
class ToolCall:
    id: str
    name: str
    arguments: dict[str, Any]


@dataclass
class Message:
    role: Role
    content: str = ""
    tool_calls: list[ToolCall] = field(default_factory=list)
    tool_call_id: str | None = None  # set on role="tool" / en role="tool"
    tool_name: str | None = None


@dataclass(frozen=True)
class Usage:
    input_tokens: int
    output_tokens: int


@dataclass(frozen=True)
class Turn:
    text: str
    tool_calls: list[ToolCall] = field(default_factory=list)
    usage: Usage | None = None


@dataclass(frozen=True)
class Tool:
    """A read-only function the model may call; the handler closes over the tenant, so the model cannot choose it (UC-124). / Función de solo lectura; el tenant queda fijado en el handler."""

    name: str
    description: str
    parameters: dict[str, Any]
    handler: Callable[[dict[str, Any]], Awaitable[str]]


class ChatModel(Protocol):
    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn: ...


def between(text: str, open_tag: str, close_tag: str) -> str:
    a = text.find(open_tag)
    b = text.rfind(close_tag)
    return text[a + len(open_tag) : b] if a >= 0 and b > a else ""


_DATE = re.compile(r"\d{4}-\d{2}-\d{2}")
_CHUNK = re.compile(r'<chunk id="([^"]+)">(.*?)</chunk>', re.DOTALL)


_TIME = re.compile(r"(?:a las )?\b(\d{1,2}):(\d{2})\b")
_TIME_HOUR = re.compile(r"\ba las (\d{1,2})\b")
_DURATION = re.compile(r"(\d+)\s*(min|hora)")
_ATTENDEES = re.compile(r"(\d+)\s*(?:personas|asistentes|invitados)")
_TODAY = re.compile(r"Hoy es (\d{4}-\d{2}-\d{2})")


def fake_intent(prompt: str) -> str:
    """The deterministic stand-in for the intent reader: regular expressions over the request, same JSON contract as a real model. / Reemplazo determinista del lector de pedidos."""
    request = between(prompt, "<request>", "</request>").lower()
    if "reserv" not in request:
        return json.dumps({"is_booking": False})
    today = date.fromisoformat(_TODAY.search(prompt).group(1)) if _TODAY.search(prompt) else None  # type: ignore[union-attr]
    found = _DATE.search(request)
    day = found.group() if found else None
    if day is None and today is not None:
        day = (today + timedelta(days=1)).isoformat() if "mañana" in request else (today.isoformat() if "hoy" in request else None)
    clock = _TIME.search(request)
    hour = _TIME_HOUR.search(request)
    start = f"{int(clock.group(1)):02d}:{clock.group(2)}" if clock else (f"{int(hour.group(1)):02d}:00" if hour else None)
    duration = _DURATION.search(request)
    minutes = int(duration.group(1)) * (60 if duration.group(2) == "hora" else 1) if duration else 60
    attendees = _ATTENDEES.search(request)
    space = "PhoneBooth" if "cabina" in request else ("PrivateOffice" if "oficina" in request else "MeetingRoom")
    return json.dumps(
        {
            "is_booking": True,
            "date": day,
            "start_time": start,
            "duration_minutes": minutes,
            "space_type": space,
            "attendees": int(attendees.group(1)) if attendees else 1,
        }
    )


class FakeChat:
    """Answers from the retrieved context (extractive) and can call the availability tool; same prompt contract as a real model, so the same pipeline and evaluation run on it.
    Responde desde el contexto recuperado y puede llamar a la herramienta; mismo contrato de prompt que un modelo real."""

    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn:
        if messages and messages[0].role == "system" and messages[0].content.startswith("Eres el lector de pedidos de reserva"):
            return Turn(fake_intent(next((m.content for m in messages if m.role == "user"), "")), usage=Usage(len(messages[-1].content) // 4 + 40, 40))
        tool_result = next((m for m in reversed(messages) if m.role == "tool"), None)
        user_text = next((m.content for m in reversed(messages) if m.role == "user"), "")
        question = between(user_text, "<question>", "</question>")

        if tool_result is not None:
            return Turn(json.dumps({"answer": tool_result.content, "sources": ["tool:check_availability"]}))

        date = _DATE.search(question)
        if any(t.name == "check_availability" for t in tools) and "disponib" in question.lower() and date:
            return Turn("", [ToolCall("call-1", "check_availability", {"date": date.group(), "durationMinutes": 60})])

        chunks = [(m.group(1), m.group(2)) for m in _CHUNK.finditer(between(user_text, "<context>", "</context>"))]
        q = set(words(question))
        scored = sorted(((sum(1 for w in words(text) if w in q), cid, text) for cid, text in chunks), key=lambda x: -x[0])
        minimum = max(1, -(-len(q) // 3))
        if scored and scored[0][0] >= minimum:
            return Turn(json.dumps({"answer": scored[0][2], "sources": [scored[0][1]]}))
        return Turn(json.dumps({"answer": "No lo sé: no encontré información sobre eso en las políticas.", "sources": []}))


class OllamaChat:
    def __init__(self, client: httpx.AsyncClient, model: str) -> None:
        self._client = client
        self._model = model

    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn:
        body: dict[str, Any] = {
            "model": self._model,
            "messages": [_ollama_message(m) for m in messages],
            "stream": False,
            "options": {"temperature": 0, "num_predict": max_tokens},
        }
        if tools:
            body["tools"] = [{"type": "function", "function": {"name": t.name, "description": t.description, "parameters": t.parameters}} for t in tools]
        response = await self._client.post("/api/chat", json=body)
        response.raise_for_status()
        data = response.json()
        message = data.get("message", {})
        calls = [ToolCall(f"call-{i}", c["function"]["name"], c["function"].get("arguments") or {}) for i, c in enumerate(message.get("tool_calls") or [])]
        usage = Usage(data.get("prompt_eval_count", 0), data.get("eval_count", 0))
        return Turn(message.get("content") or "", calls, usage)


def _ollama_message(m: Message) -> dict[str, Any]:
    if m.role == "assistant" and m.tool_calls:
        return {"role": "assistant", "content": m.content, "tool_calls": [{"function": {"name": c.name, "arguments": c.arguments}} for c in m.tool_calls]}
    if m.role == "tool":
        return {"role": "tool", "content": m.content, "tool_name": m.tool_name}
    return {"role": m.role, "content": m.content}


class AnthropicChat:
    """Registered, never called in tests: no key and no free tier (premise 16, TD-22). / Registrado, nunca se llama en tests."""

    def __init__(self, client: anthropic.AsyncAnthropic, model: str) -> None:
        self._client = client
        self._model = model

    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn:
        system, converted = anthropic_messages(messages)
        kwargs: dict[str, Any] = {"model": self._model, "max_tokens": max_tokens, "temperature": 0, "system": system, "messages": converted}
        if tools:
            kwargs["tools"] = [{"name": t.name, "description": t.description, "input_schema": t.parameters} for t in tools]
        response = await self._client.messages.create(**kwargs)
        text = "".join(b.text for b in response.content if b.type == "text")
        calls = [ToolCall(b.id, b.name, dict(b.input)) for b in response.content if b.type == "tool_use" and isinstance(b.input, dict)]
        return Turn(text, calls, Usage(response.usage.input_tokens, response.usage.output_tokens))


def anthropic_messages(messages: list[Message]) -> tuple[str, list[dict[str, Any]]]:
    """Maps our messages to the Anthropic shape: the system prompt apart, tool calls as tool_use blocks, results as tool_result blocks in a user turn. / Mapea nuestros mensajes al formato de Anthropic."""
    system = "\n".join(m.content for m in messages if m.role == "system")
    out: list[dict[str, Any]] = []
    for m in messages:
        if m.role == "system":
            continue
        if m.role == "assistant" and m.tool_calls:
            blocks: list[dict[str, Any]] = [{"type": "text", "text": m.content}] if m.content else []
            blocks += [{"type": "tool_use", "id": c.id, "name": c.name, "input": c.arguments} for c in m.tool_calls]
            out.append({"role": "assistant", "content": blocks})
        elif m.role == "tool":
            block = {"type": "tool_result", "tool_use_id": m.tool_call_id, "content": m.content}
            if out and out[-1]["role"] == "user" and isinstance(out[-1]["content"], list):
                out[-1]["content"].append(block)
            else:
                out.append({"role": "user", "content": [block]})
        else:
            out.append({"role": m.role, "content": m.content})
    return system, out


class BedrockChat:
    """Amazon Bedrock through the Converse API: one request shape for every model, tools included (UC-143). IAM signs the call, so no API key exists anywhere. Registered, never called in tests: Bedrock bills per token (TD-35).
    Amazon Bedrock por la API Converse: una forma de pedido para todos los modelos, con herramientas. IAM firma la llamada: no hay clave de API. Registrado, nunca se llama en tests."""

    def __init__(self, client: Any, model_id: str) -> None:
        self._client = client
        self._model = model_id

    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn:
        system, converted = bedrock_messages(messages)
        kwargs: dict[str, Any] = {"modelId": self._model, "messages": converted, "inferenceConfig": {"maxTokens": max_tokens, "temperature": 0}}
        if system:
            kwargs["system"] = [{"text": system}]
        if tools:
            kwargs["toolConfig"] = {
                "tools": [{"toolSpec": {"name": t.name, "description": t.description, "inputSchema": {"json": t.parameters}}} for t in tools]
            }
        response = await asyncio.to_thread(
            lambda: self._client.converse(**kwargs)
        )  # boto3 is blocking: keep the event loop free / boto3 bloquea: no frenar el bucle de eventos
        blocks = response["output"]["message"]["content"]
        text = "".join(b["text"] for b in blocks if "text" in b)
        calls = [ToolCall(b["toolUse"]["toolUseId"], b["toolUse"]["name"], dict(b["toolUse"]["input"])) for b in blocks if "toolUse" in b]
        usage = response.get("usage", {})
        return Turn(text, calls, Usage(usage.get("inputTokens", 0), usage.get("outputTokens", 0)))


def bedrock_messages(messages: list[Message]) -> tuple[str, list[dict[str, Any]]]:
    """Maps our messages to Converse: the system prompt apart, tool calls as toolUse blocks, results as toolResult blocks in a user turn (empty text blocks are refused by Bedrock, so they are left out). / Mapea nuestros mensajes a Converse."""
    system = "\n".join(m.content for m in messages if m.role == "system")
    out: list[dict[str, Any]] = []
    for m in messages:
        if m.role == "system":
            continue
        if m.role == "assistant" and m.tool_calls:
            blocks: list[dict[str, Any]] = [{"text": m.content}] if m.content else []
            blocks += [{"toolUse": {"toolUseId": c.id, "name": c.name, "input": c.arguments}} for c in m.tool_calls]
            out.append({"role": "assistant", "content": blocks})
        elif m.role == "tool":
            block = {"toolResult": {"toolUseId": m.tool_call_id, "content": [{"text": m.content or "(empty)"}]}}
            if out and out[-1]["role"] == "user" and any("toolResult" in b for b in out[-1]["content"]):
                out[-1]["content"].append(block)
            else:
                out.append({"role": "user", "content": [block]})
        else:
            out.append({"role": m.role, "content": [{"text": m.content or "(empty)"}]})
    return system, out


def make_bedrock_client(region: str, endpoint_url: str, timeout_seconds: float) -> Any:
    """The Bedrock runtime client with the default AWS credential chain (task role in ECS, profile or environment locally). / Cliente de Bedrock con la cadena de credenciales de AWS."""
    config = BotoConfig(read_timeout=timeout_seconds, connect_timeout=5, retries={"max_attempts": 2, "mode": "standard"})
    return boto3.client("bedrock-runtime", region_name=region, endpoint_url=endpoint_url or None, config=config)


class FallbackChat:
    """Uses the main model and, if it fails, a second one (UC-141). Budget and validation errors are not model failures and pass through. / Usa el modelo principal y, si falla, un segundo."""

    def __init__(self, primary: ChatModel, secondary: ChatModel) -> None:
        self._primary = primary
        self._secondary = secondary

    async def chat(self, messages: list[Message], tools: list[Tool], *, max_tokens: int) -> Turn:
        try:
            return await self._primary.chat(messages, tools, max_tokens=max_tokens)
        except MODEL_ERRORS:
            return await self._secondary.chat(messages, tools, max_tokens=max_tokens)
