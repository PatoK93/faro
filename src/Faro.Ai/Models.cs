namespace Faro.Ai;

/// <summary>A source document of one tenant, before chunking (UC-122). / Documento fuente de un tenant, antes de dividirlo (UC-122).</summary>
public sealed record PolicyDocument(string Source, string Text);

/// <summary>An indexed fragment (UC-121). / Un fragmento indexado (UC-121).</summary>
public sealed record PolicyChunk(Guid TenantId, string Source, int Ordinal, string Text, string Hash);

/// <summary>A fragment found by similarity. / Un fragmento encontrado por similitud.</summary>
public sealed record RetrievedChunk(string Source, int Ordinal, string Text, double Similarity)
{
    public string Id => $"{Source}#{Ordinal}";
}

/// <summary>A citation in the answer (UC-123). / Una cita de la respuesta (UC-123).</summary>
public sealed record Citation(string Source, string Snippet);

/// <summary>The structured answer (UC-123). / La respuesta estructurada (UC-123).</summary>
public sealed record AssistantAnswer(string Answer, IReadOnlyList<Citation> Citations, bool Grounded);

/// <summary>What the model returns (parsed from JSON); source ids point at retrieved chunks. / Lo que devuelve el modelo; los ids de fuente apuntan a fragmentos recuperados.</summary>
public sealed record ModelAnswer(string Answer, IReadOnlyList<string>? Sources);

/// <summary>The provider failed or timed out (NFR-61). / El proveedor falló o venció el tiempo (NFR-61).</summary>
public sealed class AiUnavailableException : Exception
{
    public AiUnavailableException()
    {
    }

    public AiUnavailableException(string message)
        : base(message)
    {
    }

    public AiUnavailableException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The question breaks an input limit (UC-125). / La pregunta rompe un límite de entrada (UC-125).</summary>
public sealed class InvalidQuestionException : Exception
{
    public InvalidQuestionException()
    {
    }

    public InvalidQuestionException(string message)
        : base(message)
    {
    }

    public InvalidQuestionException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Where the policies of a tenant come from (implemented by the API over the tenant data). / De dónde salen las políticas de un tenant (lo implementa la API sobre los datos del tenant).</summary>
public interface IPolicySource
{
    Task<IReadOnlyList<PolicyDocument>> GetDocumentsAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>Read-only availability for the agent tool (UC-124); tenant fixed by the server. / Disponibilidad de solo lectura para la herramienta del agente (UC-124); tenant fijado por el servidor.</summary>
public interface IAvailabilityTool
{
    Task<string> DescribeAsync(Guid tenantId, DateOnly day, int durationMinutes, CancellationToken ct);
}

/// <summary>Vector store of chunks, always filtered by tenant (UC-121). / Almacén vectorial de fragmentos, siempre filtrado por tenant (UC-121).</summary>
public interface IPolicyStore
{
    Task InitializeAsync(CancellationToken ct);

    /// <summary>Replaces the tenant's chunks with these ones; chunks whose hash is unchanged are kept. Returns (added, removed). / Reemplaza los fragmentos del tenant; los de hash igual se conservan. Devuelve (agregados, quitados).</summary>
    Task<(int Added, int Removed)> SyncAsync(Guid tenantId, IReadOnlyList<(PolicyChunk Chunk, ReadOnlyMemory<float> Embedding)> chunks, CancellationToken ct);

    Task<IReadOnlyList<string>> ExistingHashesAsync(Guid tenantId, CancellationToken ct);

    Task<IReadOnlyList<RetrievedChunk>> SearchAsync(Guid tenantId, ReadOnlyMemory<float> query, int k, CancellationToken ct);
}
