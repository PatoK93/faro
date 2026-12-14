#pragma warning disable CA1515 // Public so the minimal API validation generator discovers them. / Públicos para que el generador de validación de minimal APIs los descubra.
using System.ComponentModel.DataAnnotations;

namespace Faro.Api.Contracts;

/// <summary>A question for the support assistant (UC-123). / Una pregunta para el asistente de soporte (UC-123).</summary>
public sealed record AskRequest([property: Required, StringLength(4000, MinimumLength = 1)] string Question);

/// <summary>A cited source: the document and the fragment used. / Una fuente citada: el documento y el fragmento usado.</summary>
public sealed record CitationResponse(string Source, string Snippet);

/// <summary>The assistant's answer; grounded=false means it did not find evidence and says so. / La respuesta del asistente; grounded=false significa que no encontró evidencia y lo dice.</summary>
public sealed record AssistantAnswerResponse(string Answer, IReadOnlyList<CitationResponse> Citations, bool Grounded);
