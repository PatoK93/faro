namespace Faro.Ai;

/// <summary>A source document of one tenant, before chunking (UC-122); the API sends it, faro-ai indexes it. / Documento fuente de un tenant; la API lo envía, faro-ai lo indexa.</summary>
public sealed record PolicyDocument(string Source, string Text);

/// <summary>A citation in the answer (UC-123). / Una cita de la respuesta (UC-123).</summary>
public sealed record Citation(string Source, string Snippet);

/// <summary>The structured answer (UC-123). / La respuesta estructurada (UC-123).</summary>
public sealed record AssistantAnswer(string Answer, IReadOnlyList<Citation> Citations, bool Grounded);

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
