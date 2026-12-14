using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Api.Contracts;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>UC-120, UC-123, UC-124 and NFR-57, NFR-61 through the real API with the deterministic provider. / UC-120, UC-123, UC-124 y NFR-57, NFR-61 por la API real con el proveedor determinista.</summary>
public sealed class AssistantApiTests
{
    private static ApiFactory Fake() => new ApiFactory().With("Ai:Enabled", "true").With("Ai:Provider", "Fake").With("Ai:EmbeddingDimensions", "256").With("Ai:MinSimilarity", "0.2");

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
    public async Task Answers_from_the_tenants_own_policy_with_a_citation()
    {
        using var factory = Fake();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var response = await Ask(http, s.Url, "¿Cuánto me reembolsan si cancelo con más de 24 horas de anticipación?");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var a = (await response.Content.ReadFromJsonAsync<AssistantAnswerResponse>(ApiFactory.Json))!;
        a.Grounded.ShouldBeTrue();
        a.Answer.ShouldContain("100%");
        a.Citations.ShouldContain(c => c.Source == "politica-cancelacion");
    }

    [Fact]
    public async Task The_availability_tool_reads_the_real_slots_of_the_callers_tenant()
    {
        using var factory = Fake();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var a = (await (await Ask(http, s.Url, "¿Qué salas hay disponibles el 2026-12-08?")).Content.ReadFromJsonAsync<AssistantAnswerResponse>(ApiFactory.Json))!;
        a.Grounded.ShouldBeTrue();
        a.Answer.ShouldContain("franjas libres");
        a.Citations.ShouldContain(c => c.Source == "tool:check_availability");
    }

    [Fact]
    public async Task A_token_of_another_tenant_is_forbidden()
    {
        using var factory = Fake();
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);

        using var other = factory.CreateClientWithToken(TestTokens.Issue(b.Tenant, Roles.Member, b.Member));
        (await Ask(other, a.Url, "¿Cuánto me reembolsan?")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Ask(factory.CreateAnonymousClient(), a.Url, "¿Cuánto me reembolsan?")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Rejects_empty_and_oversized_questions()
    {
        using var factory = Fake();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        (await Ask(http, s.Url, " ")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ask(http, s.Url, new string('a', 501))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_provider_that_is_down_gives_503_and_the_rest_of_the_API_keeps_working()
    {
        using var factory = new ApiFactory().With("Ai:Enabled", "true").With("Ai:Provider", "Ollama").With("Ai:OllamaUrl", "http://127.0.0.1:1");
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var response = await Ask(http, s.Url, "¿Cuánto me reembolsan?");
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json);
        problem.GetProperty("type").GetString().ShouldBe("urn:faro:problem:assistant-unavailable");
        (await http.GetAsync($"{s.Url}/spaces/{s.Room}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
