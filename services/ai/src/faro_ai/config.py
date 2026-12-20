"""Settings from the environment (prefix FARO_AI_). Secrets never live in the repo. / Configuración desde el entorno (prefijo FARO_AI_). Los secretos nunca van en el repo."""

from enum import StrEnum

from pydantic import Field, SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


class Provider(StrEnum):
    """Which model backs the assistant; change it by configuration, no code change (UC-120, UC-130). / Qué modelo respalda al asistente; se cambia por configuración."""

    FAKE = "Fake"  # deterministic, no model: tests and CI / determinista, sin modelo
    OLLAMA = "Ollama"  # local, free (default) / local, gratis (por defecto)
    ANTHROPIC = "Anthropic"  # pay per use; never called in tests (TD-22) / pago por uso; nunca se llama en tests
    BEDROCK = "Bedrock"  # Amazon Bedrock, pay per token, IAM instead of an API key; never called in tests (TD-35) / Amazon Bedrock, pago por token, IAM en lugar de clave; nunca se llama en tests


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="FARO_AI_", extra="ignore")

    provider: Provider = Provider.OLLAMA
    # Key the .NET API sends in X-Faro-Service-Key; 16+ characters. / Clave que la API .NET manda en X-Faro-Service-Key.
    service_key: SecretStr = SecretStr("")
    # PostgreSQL + pgvector DSN; empty = in-memory store (tests). / DSN de PostgreSQL + pgvector; vacío = almacén en memoria.
    vector_dsn: str = ""
    # The .NET API, for the availability tool (called with the user's own token). / La API .NET, para la herramienta de disponibilidad.
    api_base_url: str = "http://localhost:5080"

    ollama_url: str = "http://localhost:11434"
    ollama_chat_model: str = "gemma4:12b"
    ollama_embedding_model: str = "nomic-embed-text"
    embedding_dimensions: int = Field(768, ge=8, le=4096)
    anthropic_api_key: SecretStr = SecretStr("")
    anthropic_model: str = "claude-haiku-5-5"

    # Amazon Bedrock (step 16): credentials come from the AWS chain (task role, profile, environment), never from settings. Check the model id and region in the Bedrock console before using it for real. / Credenciales de la cadena de AWS, nunca de la configuración.
    bedrock_region: str = "us-east-1"
    bedrock_model_id: str = "amazon.nova-micro-v1:0"
    bedrock_endpoint_url: str = ""  # empty = real AWS; Floci or a test double otherwise / vacío = AWS real

    timeout_seconds: float = Field(60, gt=0, le=300)
    top_k: int = Field(4, ge=1, le=20)
    min_similarity: float = Field(0.35, ge=0, le=1)
    # Hybrid search (gaps step 15, UC-234): vector + full text fused with RRF; off = the plain vector search. / Búsqueda híbrida; apagada = solo vectorial.
    hybrid_search: bool = True
    # A fragment the full-text search also found passes with this lower cosine floor (an exact term the embedding missed). / Piso de coseno para un fragmento que también encontró el texto completo.
    keyword_min_similarity: float = Field(0.2, ge=0, le=1)
    # Re-ranking of 2 x top_k candidates: none (fused order) or llm (one extra model call). / Re-ranking: none o llm (una llamada más al modelo).
    rerank: str = Field("none", pattern="^(none|llm)$")
    max_question_chars: int = Field(500, ge=10, le=4000)
    max_output_tokens: int = Field(2000, ge=100)  # 600 cut a thinking model off (step 15) / 600 cortaban a un modelo que piensa
    max_tool_rounds: int = Field(3, ge=1, le=6)

    otlp_endpoint: str = ""  # empty = telemetry is created but not exported / vacío = no se exporta

    # Agent (step 15C) / Agente (paso 15C)
    mcp_url: str = ""  # empty = {api_base_url}/mcp / vacío = {api_base_url}/mcp
    agent_max_attempts: int = Field(2, ge=1, le=3)  # days tried to find a free slot / días probados para hallar un horario libre
    agent_thread_ttl_minutes: int = Field(30, ge=1)  # a proposal not decided in this time expires / una propuesta sin decidir vence
    agent_max_model_calls: int = Field(3, ge=1, le=6)  # per run, counting retries / por corrida, con reintentos
    token_budget_per_hour: int = Field(200_000, ge=0)  # per tenant; 0 = no limit (UC-141) / por tenant; 0 = sin tope
    # Estimated price in USD per million tokens, for the cost metric; 0 = local model, no cost. Read the provider's current list before setting it. / Precio estimado en USD por millón de tokens; 0 = modelo local.
    input_price_per_million: float = Field(0, ge=0)
    output_price_per_million: float = Field(0, ge=0)
    fallback_provider: Provider | None = None  # used when the main model fails (UC-141) / se usa si falla el modelo principal
