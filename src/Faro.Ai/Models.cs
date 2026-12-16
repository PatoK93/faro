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

/// <summary>The tenant used its hourly token budget (UC-141). / El tenant agotó su tope de tokens por hora (UC-141).</summary>
public sealed class AiBudgetExceededException : Exception
{
    public AiBudgetExceededException()
    {
    }

    public AiBudgetExceededException(string message)
        : base(message)
    {
    }

    public AiBudgetExceededException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>What the person is asked to approve (UC-135). / Lo que la persona debe aprobar.</summary>
public sealed record AgentProposal(Guid SpaceId, string SpaceName, DateTimeOffset Start, DateTimeOffset End, string TimeZone, int Attendees, bool Adjusted);

/// <summary>The booking the agent created after the approval. / La reserva que creó el agente tras la aprobación.</summary>
public sealed record AgentBooking(Guid BookingId, string Status, DateTimeOffset Start, DateTimeOffset End);

/// <summary>One step of the agent: finished, or paused until a person decides. A request that is not a booking is answered by the support assistant (Citations). / Un paso del agente.</summary>
public sealed record AgentRun(string ThreadId, bool AwaitingApproval, string Answer, AgentProposal? Proposal, AgentBooking? Booking, IReadOnlyList<Citation> Citations);
