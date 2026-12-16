using System.Net;
using Faro.SharedKernel;
using Wire = Faro.Ai.Client;

namespace Faro.Ai;

/// <summary>
/// The booking agent (UC-135, UC-137) as the API sees it: starts a run and resumes it with the person's decision. The user and the token travel to faro-ai, which keeps the thread tied to that user.
/// A request that is not a booking (handoff) goes to the support assistant, a fixed flow: a question needs no agent.
/// El agente de reservas como lo ve la API: empieza una corrida y la reanuda con la decisión. Un pedido que no es reserva va al asistente de preguntas (flujo fijo).
/// </summary>
public sealed class AgentRunService(Wire.IFaroAiClient client, AssistantService assistant, TimeProvider time)
{
    public async Task<AgentRun> StartAsync(Guid tenantId, string userId, string request, string? authorization, CancellationToken ct)
    {
        var body = new Wire.AgentStartRequest(request ?? string.Empty, time.GetUtcNow(), userId);
        var response = await CallAsync(() => client.StartAgentAsync(tenantId, authorization, body, ct), ct).ConfigureAwait(false);
        if (!response.Handoff)
        {
            return Map(response, []);
        }

        var answer = await assistant.AskAsync(tenantId, request ?? string.Empty, authorization, ct).ConfigureAwait(false);
        return new AgentRun(response.ThreadId, false, answer.Answer, null, null, answer.Citations);
    }

    public async Task<AgentRun> DecideAsync(Guid tenantId, string userId, string threadId, bool approve, string? authorization, CancellationToken ct)
    {
        var body = new Wire.AgentDecisionRequest(approve, userId);
        return Map(await CallAsync(() => client.DecideAgentAsync(tenantId, threadId, authorization, body, ct), ct).ConfigureAwait(false), []);
    }

    private static AgentRun Map(Wire.AgentResponse r, IReadOnlyList<Citation> citations) => new(
        r.ThreadId,
        r.Status == Wire.AgentResponseStatus.AwaitingApproval,
        r.Answer,
        r.Proposal is { } p ? new AgentProposal(p.SpaceId, p.SpaceName, p.Start, p.End, p.TimeZone, p.Attendees, p.Adjusted) : null,
        r.Booking is { } b ? new AgentBooking(b.BookingId, b.Status, b.Start, b.End) : null,
        citations);

    private static async Task<Wire.AgentResponse> CallAsync(Func<Task<Wire.AgentResponse>> call, CancellationToken ct)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Wire.FaroAiException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
        {
            throw new InvalidQuestionException(Detail(e), e);
        }
        catch (Wire.FaroAiException e) when (e.StatusCode == (int)HttpStatusCode.NotFound)
        {
            throw new NotFoundException("The agent thread does not exist or is not open. / El hilo del agente no existe o no está abierto.", e);
        }
        catch (Wire.FaroAiException e) when (e.StatusCode == (int)HttpStatusCode.TooManyRequests)
        {
            throw new AiBudgetExceededException(Detail(e), e);
        }
        catch (Wire.FaroAiException e)
        {
            throw new AiUnavailableException("The assistant service failed. / El servicio del asistente falló.", e);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new AiUnavailableException("The assistant service did not answer. / El servicio del asistente no respondió.", e);
        }
    }

    private static string Detail(Wire.FaroAiException e) =>
        e is Wire.FaroAiException<Wire.Problem> p && !string.IsNullOrWhiteSpace(p.Result.Detail) ? p.Result.Detail : "Bad request. / Solicitud inválida.";
}
