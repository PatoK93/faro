#pragma warning disable CA1515 // Public so the minimal API validation generator discovers them. / Públicos para que el generador de validación de minimal APIs los descubra.
using System.ComponentModel.DataAnnotations;

namespace Faro.Api.Contracts;

/// <summary>A question for the support assistant (UC-123). / Una pregunta para el asistente de soporte (UC-123).</summary>
public sealed record AskRequest([property: Required, StringLength(4000, MinimumLength = 1)] string Question);

/// <summary>A cited source: the document and the fragment used. / Una fuente citada: el documento y el fragmento usado.</summary>
public sealed record CitationResponse(string Source, string Snippet);

/// <summary>The assistant's answer; grounded=false means it did not find evidence and says so. / La respuesta del asistente; grounded=false significa que no encontró evidencia y lo dice.</summary>
public sealed record AssistantAnswerResponse(string Answer, IReadOnlyList<CitationResponse> Citations, bool Grounded);

/// <summary>A booking request in natural language for the agent (UC-137). / Un pedido de reserva en lenguaje natural para el agente.</summary>
public sealed record AgentRequest([property: Required, StringLength(4000, MinimumLength = 1)] string Request);

/// <summary>The person's decision on the proposal of a paused run. / La decisión de la persona sobre la propuesta de una corrida en pausa.</summary>
public sealed record AgentDecisionRequest(bool Approve);

/// <summary>The proposed booking: exactly this is what gets booked if approved. / La reserva propuesta: se reserva exactamente esto si se aprueba.</summary>
public sealed record AgentProposalResponse(Guid SpaceId, string SpaceName, DateTimeOffset Start, DateTimeOffset End, string TimeZone, int Attendees, bool Adjusted);

public sealed record AgentBookingResponse(Guid BookingId, string Status, DateTimeOffset Start, DateTimeOffset End);

/// <summary>status: completed, or awaitingApproval (resume with the decision endpoint). Citations are filled when the request was a question, answered by the support assistant. / status: completed o awaitingApproval.</summary>
public sealed record AgentRunResponse(string ThreadId, string Status, string Answer, AgentProposalResponse? Proposal, AgentBookingResponse? Booking, IReadOnlyList<CitationResponse> Citations);
