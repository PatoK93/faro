using Asp.Versioning;
using Faro.Ai;
using Faro.Api.Contracts;
using Faro.Api.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Faro.Api.Endpoints;

internal static class AssistantEndpoints
{
    /// <summary>The support assistant (UC-123). The tenant is the route's and must be the token's (BR-61); the model never picks it. / El asistente de soporte (UC-123). El tenant es el de la ruta y debe ser el del token (BR-61); el modelo nunca lo elige.</summary>
    public static void MapAssistant(this IEndpointRouteBuilder app)
    {
        var versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        var group = app.MapGroup("/api/v{version:apiVersion}/tenants/{tenantId:guid}/assistant").WithApiVersionSet(versions).RequireRateLimiting("per-client");

        group.MapPost("/ask", async Task<Results<Ok<AssistantAnswerResponse>, NotFound>> (Guid tenantId, AskRequest r, HttpContext http, AssistantService assistant, IOptions<AiOptions> options, CancellationToken ct) =>
        {
            if (!options.Value.Enabled)
            {
                return TypedResults.NotFound();
            }

            var a = await assistant.AskAsync(tenantId, r.Question, http.Request.Headers.Authorization.ToString(), ct).ConfigureAwait(false);
            return TypedResults.Ok(new AssistantAnswerResponse(a.Answer, a.Citations.Select(c => new CitationResponse(c.Source, c.Snippet)).ToList(), a.Grounded));
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("AskAssistant")
            .WithSummary("Ask the support assistant; answers cite their sources / Preguntar al asistente de soporte; las respuestas citan sus fuentes");
    }
}
