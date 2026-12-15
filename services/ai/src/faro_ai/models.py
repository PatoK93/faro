"""The service contract (OpenAPI) and the internal records. / El contrato del servicio (OpenAPI) y los registros internos."""

from dataclasses import dataclass
from datetime import date

from pydantic import BaseModel, ConfigDict, Field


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

    @property
    def id(self) -> str:
        return f"{self.source}#{self.ordinal}"


class InvalidQuestionError(Exception):
    """The question breaks an input limit (UC-125). / La pregunta rompe un límite de entrada."""


class UnavailableError(Exception):
    """The provider failed or timed out (NFR-61). / El proveedor falló o venció el tiempo."""
