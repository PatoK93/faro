using Asp.Versioning;
using Faro.Ai;
using Faro.Api.Contracts;
using Faro.Api.Security;
using Faro.SharedKernel;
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

        group.MapPost("/agent", async Task<Results<Ok<AgentRunResponse>, NotFound>> (Guid tenantId, AgentRequest r, HttpContext http, CurrentUser user, AgentRunService agent, IOptions<AiOptions> options, CancellationToken ct) =>
        {
            if (!options.Value.Enabled)
            {
                return TypedResults.NotFound();
            }

            var run = await agent.StartAsync(tenantId, user.Subject ?? throw new AccessDeniedException(), r.Request, http.Request.Headers.Authorization.ToString(), ct).ConfigureAwait(false);
            return TypedResults.Ok(ToResponse(run));
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("StartAssistantAgent")
            .WithSummary("Ask the booking agent: it proposes a booking and waits for approval / Pedirle una reserva al agente: propone y espera la aprobación");

        group.MapPost("/agent/{threadId}/decision", async Task<Results<Ok<AgentRunResponse>, NotFound>> (Guid tenantId, string threadId, AgentDecisionRequest r, HttpContext http, CurrentUser user, AgentRunService agent, IOptions<AiOptions> options, CancellationToken ct) =>
        {
            if (!options.Value.Enabled)
            {
                return TypedResults.NotFound();
            }

            var run = await agent.DecideAsync(tenantId, user.Subject ?? throw new AccessDeniedException(), threadId, r.Approve, http.Request.Headers.Authorization.ToString(), ct).ConfigureAwait(false);
            return TypedResults.Ok(ToResponse(run));
        }).RequireAuthorization(FaroPolicies.Tenant).WithName("DecideAssistantAgent")
            .WithSummary("Approve or reject the proposal of a paused run; only who started it can decide / Aprobar o rechazar la propuesta; solo decide quien la empezó");
    }

    private static AgentRunResponse ToResponse(AgentRun run) => new(
        run.ThreadId,
        run.AwaitingApproval ? "awaitingApproval" : "completed",
        run.Answer,
        run.Proposal is { } p ? new AgentProposalResponse(p.SpaceId, p.SpaceName, p.Start, p.End, p.TimeZone, p.Attendees, p.Adjusted) : null,
        run.Booking is { } b ? new AgentBookingResponse(b.BookingId, b.Status, b.Start, b.End) : null,
        [.. run.Citations.Select(c => new CitationResponse(c.Source, c.Snippet))]);
}
