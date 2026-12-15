#pragma warning disable CA2000 // The handler is owned by the test host for the whole test. / El handler es del host de prueba durante todo el test.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Faro.Api.Contracts;
using Faro.Messaging;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-120, UC-123, UC-124, UC-129 and NFR-57, NFR-61 through the real API; faro-ai (Python) is replaced by a handler on the typed client. What faro-ai does with the policies (RAG, citations, evaluation)
/// is tested in services/ai with pytest, and the whole chain runs in the Compose end-to-end tests.
/// Por la API real; faro-ai (Python) se reemplaza por un handler en el cliente tipado. Lo que faro-ai hace con las políticas se prueba en services/ai con pytest, y la cadena completa corre en los e2e de Compose.
/// </summary>
public sealed class AssistantApiTests
{
    private const string ServiceKey = "0123456789abcdef-test-key";

    /// <summary>A faro-ai that records what the API sends and answers as the real one would. / Un faro-ai que registra lo que envía la API y responde como el real.</summary>
    private sealed class FakeFaroAi(Func<JsonElement, HttpResponseMessage>? respond = null) : HttpMessageHandler
    {
        public List<(Uri Uri, string? Authorization, string? Key, JsonElement Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone();
            Seen.Add((request.RequestUri!, request.Headers.Authorization?.ToString(), request.Headers.TryGetValues(ServiceAuthOptions.HeaderName, out var k) ? k.Single() : null, body));
            return (respond ?? Answer)(body);
        }

        private static HttpResponseMessage Answer(JsonElement body)
        {
            var question = body.GetProperty("question").GetString()!;
            if (string.IsNullOrWhiteSpace(question) || question.Length > 500)
            {
                return Problem(HttpStatusCode.BadRequest, "bad-request", "The question breaks a limit.");
            }

            var policy = body.GetProperty("policies").EnumerateArray().First(p => p.GetProperty("source").GetString() == "politica-cancelacion");
            return Json(HttpStatusCode.OK, new { answer = policy.GetProperty("text").GetString(), grounded = true, citations = new[] { new { source = "politica-cancelacion", snippet = "snippet" } } });
        }

        public static HttpResponseMessage Problem(HttpStatusCode status, string kind, string detail) =>
            Json(status, new { type = $"urn:faro:problem:{kind}", title = "x", status = (int)status, detail });

        private static HttpResponseMessage Json(HttpStatusCode status, object value) =>
            new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, status == HttpStatusCode.OK ? "application/json" : "application/problem+json") };
    }

    private static ApiFactory With(FakeFaroAi ai) =>
        new ApiFactory { AiHandler = () => ai }.With("Ai:Enabled", "true").With("Ai:ServiceUrl", "http://faro-ai:5100").With("ServiceAuth:Key", ServiceKey);

    private static Task<HttpResponseMessage> Ask(HttpClient http, string url, string question) =>
        http.PostAsJsonAsync($"{url}/assistant/ask", new AskRequest(question), ApiFactory.Json);

    [Fact]
    public async Task Is_off_by_default()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        (await Ask(http, s.Url, "¿Cuánto me reembolsan?")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sends_faro_ai_the_tenants_own_policies_the_users_token_and_the_service_key()
    {
        var ai = new FakeFaroAi();
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var response = await Ask(http, s.Url, "¿Cuánto me reembolsan si cancelo con más de 24 horas de anticipación?");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var a = (await response.Content.ReadFromJsonAsync<AssistantAnswerResponse>(ApiFactory.Json))!;
        a.Grounded.ShouldBeTrue();
        a.Answer.ShouldContain("100%");
        a.Citations.ShouldContain(c => c.Source == "politica-cancelacion");

        var seen = ai.Seen.ShouldHaveSingleItem();
        seen.Uri.AbsolutePath.ShouldBe($"/v1/tenants/{s.Tenant}/assistant/ask");
        seen.Authorization.ShouldNotBeNull().ShouldStartWith("Bearer ");
        seen.Key.ShouldBe(ServiceKey);
        seen.Body.GetProperty("policies").EnumerateArray().Select(p => p.GetProperty("source").GetString()).ShouldContain("politica-cancelacion");
        seen.Body.GetProperty("today").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_token_of_another_tenant_is_forbidden_and_faro_ai_is_never_called()
    {
        var ai = new FakeFaroAi();
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);

        using var other = factory.CreateClientWithToken(TestTokens.Issue(b.Tenant, Roles.Member, b.Member));
        (await Ask(other, a.Url, "¿Cuánto me reembolsan?")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Ask(factory.CreateAnonymousClient(), a.Url, "¿Cuánto me reembolsan?")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        ai.Seen.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rejects_empty_and_oversized_questions_with_the_400_faro_ai_gives()
    {
        using var factory = With(new FakeFaroAi());
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        (await Ask(http, s.Url, " ")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ask(http, s.Url, new string('a', 501))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_faro_ai_that_is_down_or_fails_gives_503_and_the_rest_of_the_API_keeps_working(bool respondsWith503)
    {
        using var factory = respondsWith503
            ? With(new FakeFaroAi(_ => FakeFaroAi.Problem(HttpStatusCode.ServiceUnavailable, "assistant-unavailable", "The model did not answer in time.")))
            : new ApiFactory().With("Ai:Enabled", "true").With("Ai:ServiceUrl", "http://127.0.0.1:1").With("ServiceAuth:Key", ServiceKey);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var response = await Ask(http, s.Url, "¿Cuánto me reembolsan?");
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        problem.GetProperty("type").GetString().ShouldBe("urn:faro:problem:assistant-unavailable");
        (await http.GetAsync($"{s.Url}/spaces/{s.Room}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
