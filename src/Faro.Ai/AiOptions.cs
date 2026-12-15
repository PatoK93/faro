using System.ComponentModel.DataAnnotations;

namespace Faro.Ai;

/// <summary>
/// Bound from the "Ai" section. The model, the embeddings and the vector store are faro-ai's now (services/ai): switching provider or model is a faro-ai setting and changes nothing here (UC-130).
/// Se lee de la sección "Ai". El modelo, los embeddings y el almacén vectorial son de faro-ai (services/ai): cambiar de proveedor o de modelo es una configuración de faro-ai y no cambia nada acá.
/// </summary>
public sealed class AiOptions
{
    public const string Section = "Ai";

    /// <summary>Master switch: without it the assistant endpoint answers 404. / Interruptor general: sin él el endpoint del asistente responde 404.</summary>
    public bool Enabled { get; set; }

    /// <summary>Base URL of faro-ai. / URL base de faro-ai.</summary>
    [Required]
    public Uri ServiceUrl { get; set; } = new("http://localhost:5100");

    /// <summary>Hard time limit of one question; beyond it the API answers 503 (NFR-61). Keep it a bit above faro-ai's own limit. / Límite de una pregunta; pasado eso la API responde 503 (NFR-61).</summary>
    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 70;
}
