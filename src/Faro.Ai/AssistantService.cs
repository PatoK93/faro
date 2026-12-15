using System.Net;
using Wire = Faro.Ai.Client;

namespace Faro.Ai;

/// <summary>
/// The support assistant (UC-123 to UC-125) as the API sees it: it builds the tenant's policies from its own data, asks faro-ai (Python, services/ai) and maps its problems to the API's.
/// The tenant is the caller's (from the token, BR-61); the user's token travels so faro-ai's availability tool reads through the API with the user's own rights.
/// El asistente de soporte como lo ve la API: arma las políticas del tenant desde sus datos, le pregunta a faro-ai (Python) y traduce sus problemas a los de la API.
/// </summary>
public sealed class AssistantService(Wire.IFaroAiClient client, IPolicySource policies, TimeProvider time)
{
    public async Task<AssistantAnswer> AskAsync(Guid tenantId, string question, string? authorization, CancellationToken ct)
    {
        var docs = await policies.GetDocumentsAsync(tenantId, ct).ConfigureAwait(false);
        var request = new Wire.AskRequest(docs.Select(d => new Wire.PolicyDocument(d.Source, d.Text)).ToList(), question ?? string.Empty, time.GetUtcNow());
        try
        {
            var response = await client.AskAssistantAsync(tenantId, authorization, request, ct).ConfigureAwait(false);
            return new AssistantAnswer(response.Answer, response.Citations.Select(c => new Citation(c.Source, c.Snippet)).ToList(), response.Grounded);
        }
        catch (Wire.FaroAiException e) when (e.StatusCode == (int)HttpStatusCode.BadRequest)
        {
            throw new InvalidQuestionException(Detail(e), e);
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
