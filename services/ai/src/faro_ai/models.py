"""The service contract (OpenAPI) and the internal records. / El contrato del servicio (OpenAPI) y los registros internos."""

from dataclasses import dataclass
from datetime import date, datetime
from typing import Literal
from uuid import UUID

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class PolicyDocument(BaseModel):
    """A source document of one tenant, before chunking (UC-122). / Documento fuente de un tenant, antes de dividirlo."""

    source: str = Field(min_length=1, max_length=100)
    text: str = Field(max_length=20000)


class AskRequest(BaseModel):
    """The question, today's date (UTC) and the tenant's current policies; the API builds them from its own data. / La pregunta, la fecha de hoy y las políticas vigentes del tenant."""

    question: str = Field(max_length=4000)
    today: date
    policies: list[PolicyDocument] = Field(max_length=50)


class Citation(BaseModel):
    source: str
    snippet: str


class AskResponse(BaseModel):
    """The structured answer (UC-123): every citation points at something really retrieved. / La respuesta estructurada: cada cita apunta a algo realmente recuperado."""

    answer: str
    citations: list[Citation]
    grounded: bool


class Problem(BaseModel):
    """RFC 9457 problem details. / Detalle de problema RFC 9457."""

    model_config = ConfigDict(extra="allow")

    type: str
    title: str
    status: int
    detail: str = ""


@dataclass(frozen=True)
class Chunk:
    tenant_id: str
    source: str
    ordinal: int
    text: str
    hash: str


@dataclass(frozen=True)
class Retrieved:
    source: str
    ordinal: int
    text: str
    similarity: float
    # True when the full-text search also matched it (gaps step 15, UC-234): a keyword hit passes the gate even with a low cosine. / True si también lo encontró la búsqueda de texto completo.
    keyword: bool = False

    @property
    def id(self) -> str:
        return f"{self.source}#{self.ordinal}"


class InvalidQuestionError(Exception):
    """The question breaks an input limit (UC-125). / La pregunta rompe un límite de entrada."""


class UnavailableError(Exception):
    """The provider failed or timed out (NFR-61). / El proveedor falló o venció el tiempo."""


# --- Agent contract (step 15C, UC-135, UC-137) / Contrato del agente ---


class CamelModel(BaseModel):
    """camelCase on the wire, like the .NET API. / camelCase en el cable, como la API .NET."""

    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


class AgentStartRequest(CamelModel):
    """A booking request in natural language; the API sends the signed-in user's id, so the thread belongs to that user only. / Un pedido de reserva en lenguaje natural; el hilo es solo de ese usuario."""

    request: str = Field(max_length=4000)
    today: date
    user_id: str = Field(min_length=1, max_length=200)


class AgentDecisionRequest(CamelModel):
    approve: bool
    user_id: str = Field(min_length=1, max_length=200)


class AgentProposal(CamelModel):
    """What the human is asked to approve: exactly this is what gets booked. / Lo que la persona aprueba: se reserva exactamente esto."""

    space_id: UUID
    space_name: str
    start: datetime
    end: datetime
    time_zone: str
    attendees: int
    adjusted: bool = Field(description="True when the asked time was not free and the nearest free one is proposed / true si el horario pedido no estaba libre")


class AgentBooking(CamelModel):
    booking_id: UUID
    status: str
    start: datetime
    end: datetime


class AgentResponse(CamelModel):
    """completed: done (or nothing to do); awaitingApproval: paused until decision. handoff: not a booking request, ask the support assistant. / completed o awaitingApproval; handoff: no es una reserva."""

    thread_id: str
    status: Literal["completed", "awaitingApproval"]
    answer: str
    proposal: AgentProposal | None = None
    booking: AgentBooking | None = None
    handoff: bool = False


class NotFoundError(Exception):
    """Unknown, expired, finished or somebody else's thread (UC-137). / Hilo inexistente, vencido, terminado o de otra persona."""


class BudgetExceededError(Exception):
    """The tenant used its hourly token budget (UC-141). / El tenant agotó su tope de tokens por hora."""
