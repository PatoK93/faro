using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Faro.Ai;
using Faro.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Wire = Faro.Ai.Client;

namespace Faro.Ai.Tests;

/// <summary>
/// The API side of the assistant (UC-123 to UC-125, UC-129, UC-130): it talks to faro-ai through the NSwag client generated from services/ai/openapi.json and maps its problems.
/// The RAG, the citations and the evaluation are tested in services/ai with pytest.
/// El lado de la API del asistente: habla con faro-ai por el cliente NSwag generado desde services/ai/openapi.json y traduce sus problemas. El RAG, las citas y la evaluación se prueban en services/ai con pytest.
/// </summary>
public sealed class AssistantServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedPolicies : IPolicySource
    {
        public Task<IReadOnlyList<PolicyDocument>> GetDocumentsAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<PolicyDocument>>([new PolicyDocument("datos-generales", "Hay 10 minutos de limpieza.")]);
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, status == HttpStatusCode.OK ? "application/json" : "application/problem+json") };

    private static AssistantService Build(Stub stub)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ai:ServiceUrl"] = "http://faro-ai:5100",
            ["ServiceAuth:Key"] = "0123456789abcdef-key",
        }).Build());
        services.AddServiceKey(isDevelopment: false);
        services.AddFaroAi().ConfigurePrimaryHttpMessageHandler(() => stub);
        services.AddSingleton<IPolicySource>(new FixedPolicies());
        services.AddSingleton<TimeProvider>(new FixedTime(Now));
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<AssistantService>();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task Sends_the_tenants_policies_the_users_token_and_the_service_key_and_maps_the_answer()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, new { answer = "10 minutos.", grounded = true, citations = new[] { new { source = "datos-generales", snippet = "Hay 10 minutos" } } }));
        var answer = await Build(stub).AskAsync(Tenant, "¿Cuánta limpieza?", "Bearer user-token", TestContext.Current.CancellationToken);

        answer.Grounded.ShouldBeTrue();
        answer.Answer.ShouldBe("10 minutos.");
        answer.Citations.ShouldHaveSingleItem().Source.ShouldBe("datos-generales");

        var (request, body) = stub.Seen.ShouldHaveSingleItem();
        request.RequestUri!.AbsolutePath.ShouldBe($"/v1/tenants/{Tenant}/assistant/ask");
        request.Headers.GetValues("Authorization").ShouldHaveSingleItem().ShouldBe("Bearer user-token");
        request.Headers.GetValues(ServiceAuthOptions.HeaderName).ShouldHaveSingleItem().ShouldBe("0123456789abcdef-key");
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("question").GetString().ShouldBe("¿Cuánta limpieza?");
        json.RootElement.GetProperty("today").GetString().ShouldStartWith("2026-12-14");
        json.RootElement.GetProperty("policies").EnumerateArray().Single().GetProperty("source").GetString().ShouldBe("datos-generales");
    }

    [Fact]
    public async Task A_400_from_faro_ai_is_an_invalid_question_with_its_detail()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.BadRequest, new { type = "urn:faro:problem:bad-request", title = "Bad request", status = 400, detail = "The question is empty." }));
        var e = await Should.ThrowAsync<InvalidQuestionException>(() => Build(stub).AskAsync(Tenant, " ", null, TestContext.Current.CancellationToken));
        e.Message.ShouldBe("The question is empty.");
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Any_other_failure_of_faro_ai_is_unavailable(HttpStatusCode status)
    {
        var stub = new Stub(_ => Json(status, new { type = "urn:faro:problem:x", title = "x", status = (int)status, detail = "no" }));
        await Should.ThrowAsync<AiUnavailableException>(() => Build(stub).AskAsync(Tenant, "hola", null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_service_that_is_down_is_unavailable()
    {
        var stub = new Stub(_ => throw new HttpRequestException("connection refused"));
        await Should.ThrowAsync<AiUnavailableException>(() => Build(stub).AskAsync(Tenant, "hola", null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_an_outage()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var stub = new Stub(_ => throw new TaskCanceledException());
        await Should.ThrowAsync<TaskCanceledException>(() => Build(stub).AskAsync(Tenant, "hola", null, cts.Token));
    }
}
