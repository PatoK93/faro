using System.ComponentModel.DataAnnotations;

namespace Faro.Ai;

/// <summary>Which model backs IChatClient (UC-120). / Qué modelo respalda a IChatClient (UC-120).</summary>
public enum AiProvider
{
    /// <summary>Deterministic client for tests and CI, no model. / Cliente determinista para tests y CI, sin modelo.</summary>
    Fake,

    /// <summary>Local Ollama (default, free). / Ollama local (por defecto, gratis).</summary>
    Ollama,

    /// <summary>Anthropic API (pay per use; manual tests only, NFR-60). / API de Anthropic (pago por uso; solo pruebas manuales, NFR-60).</summary>
    Anthropic,
}

/// <summary>Bound from the "Ai" section. Secrets (the API key) come from user-secrets or the environment, never from the repo (NFR-59). / Se lee de la sección "Ai". Los secretos (la clave) salen de user-secrets o del entorno, nunca del repo (NFR-59).</summary>
public sealed class AiOptions
{
    public const string Section = "Ai";

    /// <summary>Master switch: without it the assistant endpoint answers 404. / Interruptor general: sin él el endpoint del asistente responde 404.</summary>
    public bool Enabled { get; set; }

    public AiProvider Provider { get; set; } = AiProvider.Ollama;

    /// <summary>Connection string of the PostgreSQL with pgvector; empty = in-memory store (tests). / Cadena de conexión del PostgreSQL con pgvector; vacía = almacén en memoria (tests).</summary>
    public string? VectorConnectionString { get; set; }

    public Uri OllamaUrl { get; set; } = new("http://localhost:11434");

    public string OllamaChatModel { get; set; } = "gemma4:12b";

    /// <summary>Embedding model; its output size must equal <see cref="EmbeddingDimensions"/>. / Modelo de embeddings; su tamaño de salida debe igualar <see cref="EmbeddingDimensions"/>.</summary>
    public string OllamaEmbeddingModel { get; set; } = "nomic-embed-text";

    [Range(8, 4096)]
    public int EmbeddingDimensions { get; set; } = 768;

    /// <summary>Key for the Anthropic provider: user-secrets "Ai:AnthropicApiKey" or env AI__ANTHROPICAPIKEY. / Clave para Anthropic: user-secrets o variable de entorno.</summary>
    public string? AnthropicApiKey { get; set; }

    public string AnthropicModel { get; set; } = "claude-haiku-5-5";

    /// <summary>Hard time limit of one question; beyond it the API answers 503 (NFR-61). / Límite de una pregunta; pasado eso la API responde 503 (NFR-61).</summary>
    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 60;

    [Range(1, 20)]
    public int TopK { get; set; } = 4;

    /// <summary>A tenant's policies are checked again (hash by hash, only changed text is embedded) when the last check is older than this; 0 = on every question. / Las políticas de un tenant se revisan de nuevo (por hash, solo se vectoriza lo que cambió) si la última revisión es más vieja; 0 = en cada pregunta.</summary>
    [Range(0, 1440)]
    public int ReindexMinutes { get; set; } = 5;

    /// <summary>Below this cosine similarity the assistant says it does not know (UC-123). / Bajo esta similitud coseno el asistente dice que no sabe (UC-123).</summary>
    [Range(0, 1)]
    public double MinSimilarity { get; set; } = 0.35;

    [Range(10, 4000)]
    public int MaxQuestionChars { get; set; } = 500;

    /// <summary>Price per million tokens, to estimate cost per query in the metrics/docs (UC-127). 0 = free (local). / Precio por millón de tokens para estimar el costo (UC-127). 0 = gratis (local).</summary>
    public decimal InputPricePerMillion { get; set; }

    public decimal OutputPricePerMillion { get; set; }
}
