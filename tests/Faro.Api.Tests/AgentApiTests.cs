#pragma warning disable CA2000 // The handler is owned by the test host for the whole test. / El handler es del host de prueba durante todo el test.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Faro.Api.Contracts;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-135, UC-137, NFR-68 through the real API; faro-ai (Python) is a handler on the typed client. The agent itself (graph, approval, checkpoint) is tested with pytest in services/ai
/// and the whole chain in the Compose end-to-end tests. Here: who may call it, what travels to faro-ai and how its problems come back.
/// Por la API real; faro-ai es un handler. El agente se prueba con pytest y la cadena completa en los e2e de Compose: acá, quién puede llamar, qué viaja y cómo vuelven los problemas.
/// </summary>
public sealed class AgentApiTests
{
    private const string ServiceKey = "0123456789abcdef-test-key";
    private static readonly Guid Space = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private sealed class FakeFaroAi(Func<Uri, JsonElement, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(Uri Uri, string? Authorization, JsonElement Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone();
            Seen.Add((request.RequestUri!, request.Headers.Authorization?.ToString(), body));
            return respond(request.RequestUri!, body);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object value) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, status == HttpStatusCode.OK ? "application/json" : "application/problem+json") };

    private static HttpResponseMessage Problem(HttpStatusCode status) => Json(status, new { type = "urn:faro:problem:x", title = "x", status = (int)status, detail = "detail from faro-ai" });

    private static object Awaiting() => new
    {
        threadId = "t1",
        status = "awaitingApproval",
        answer = "Te propongo Sala Aurora. ¿Aprobás?",
        proposal = new { spaceId = Space, spaceName = "Sala Aurora", start = "2026-12-08T12:00:00+00:00", end = "2026-12-08T13:00:00+00:00", timeZone = "America/Argentina/Buenos_Aires", attendees = 4, adjusted = false },
        booking = (object?)null,
        handoff = false,
    };

    private static ApiFactory With(FakeFaroAi ai, bool enabled = true) =>
        new ApiFactory { AiHandler = () => ai }.With("Ai:Enabled", enabled ? "true" : "false").With("Ai:ServiceUrl", "http://faro-ai:5100").With("ServiceAuth:Key", ServiceKey);

    private static Task<HttpResponseMessage> Start(HttpClient http, string url, string request = "Reservá una sala mañana a las 9") =>
        http.PostAsJsonAsync($"{url}/assistant/agent", new AgentRequest(request), ApiFactory.Json);

    [Fact]
    public async Task Starts_a_run_sending_faro_ai_the_user_the_token_and_returns_the_proposal_to_approve()
    {
        var ai = new FakeFaroAi((_, _) => Json(HttpStatusCode.OK, Awaiting()));
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        using var member = factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Member, s.Member, subject: "kc-user-7"));

        var response = await Start(member, s.Url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var run = (await response.Content.ReadFromJsonAsync<AgentRunResponse>(ApiFactory.Json))!;
        (run.ThreadId, run.Status).ShouldBe(("t1", "awaitingApproval"));
        run.Proposal.ShouldNotBeNull().SpaceName.ShouldBe("Sala Aurora");
        run.Booking.ShouldBeNull();

        var seen = ai.Seen.ShouldHaveSingleItem();
        seen.Uri.AbsolutePath.ShouldBe($"/v1/tenants/{s.Tenant}/agent/runs");
        seen.Authorization.ShouldNotBeNull().ShouldStartWith("Bearer ");
        seen.Body.GetProperty("userId").GetString().ShouldBe("kc-user-7");
    }

    [Fact]
    public async Task Resumes_with_the_decision_and_returns_the_booking()
    {
        var ai = new FakeFaroAi((uri, _) => uri.AbsolutePath.EndsWith("/decision", StringComparison.Ordinal)
            ? Json(HttpStatusCode.OK, new { threadId = "t1", status = "completed", answer = "Reserva creada.", proposal = (object?)null, booking = new { bookingId = Guid.NewGuid(), status = "Pending", start = "2026-12-08T12:00:00+00:00", end = "2026-12-08T13:00:00+00:00" }, handoff = false })
            : Json(HttpStatusCode.OK, Awaiting()));
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        using var member = factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Member, s.Member));

        var response = await member.PostAsJsonAsync($"{s.Url}/assistant/agent/t1/decision", new AgentDecisionRequest(true), ApiFactory.Json);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var run = (await response.Content.ReadFromJsonAsync<AgentRunResponse>(ApiFactory.Json))!;
        (run.Status, run.Booking.ShouldNotBeNull().Status).ShouldBe(("completed", "Pending"));
        ai.Seen.ShouldHaveSingleItem().Body.GetProperty("approve").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_request_that_is_not_a_booking_is_answered_by_the_support_assistant_with_its_citations()
    {
        var ai = new FakeFaroAi((uri, _) => uri.AbsolutePath.EndsWith("/agent/runs", StringComparison.Ordinal)
            ? Json(HttpStatusCode.OK, new { threadId = "t2", status = "completed", answer = "x", proposal = (object?)null, booking = (object?)null, handoff = true })
            : Json(HttpStatusCode.OK, new { answer = "Se reembolsa el 100%.", grounded = true, citations = new[] { new { source = "politica-cancelacion", snippet = "s" } } }));
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var run = (await (await Start(http, s.Url, "¿Cuánto me reembolsan?")).Content.ReadFromJsonAsync<AgentRunResponse>(ApiFactory.Json))!;
        run.Answer.ShouldContain("100%");
        run.Citations.ShouldContain(c => c.Source == "politica-cancelacion");
        ai.Seen.Select(x => x.Uri.AbsolutePath).ShouldBe([$"/v1/tenants/{s.Tenant}/agent/runs", $"/v1/tenants/{s.Tenant}/assistant/ask"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable)]
    public async Task Problems_of_faro_ai_come_back_as_the_APIs(HttpStatusCode fromAi, HttpStatusCode expected)
    {
        using var factory = With(new FakeFaroAi((_, _) => Problem(fromAi)));
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        (await member(factory, s).PostAsJsonAsync($"{s.Url}/assistant/agent/t1/decision", new AgentDecisionRequest(true), ApiFactory.Json)).StatusCode.ShouldBe(expected);

        static HttpClient member(ApiFactory f, Seed s) => f.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Member, s.Member));
    }

    [Fact]
    public async Task Another_tenants_token_and_anonymous_callers_never_reach_faro_ai_and_it_is_off_by_default()
    {
        var ai = new FakeFaroAi((_, _) => Json(HttpStatusCode.OK, Awaiting()));
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);
        using var other = factory.CreateClientWithToken(TestTokens.Issue(b.Tenant, Roles.Member, b.Member));
        (await Start(other, a.Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await other.PostAsJsonAsync($"{a.Url}/assistant/agent/t1/decision", new AgentDecisionRequest(true), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Start(factory.CreateAnonymousClient(), a.Url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        ai.Seen.ShouldBeEmpty();

        using var off = With(ai, enabled: false);
        using var offHttp = off.CreateClient();
        var s = await off.SeedAsync(offHttp);
        (await Start(offHttp, s.Url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Rejects_an_empty_request_before_calling_faro_ai()
    {
        var ai = new FakeFaroAi((_, _) => Json(HttpStatusCode.OK, Awaiting()));
        using var factory = With(ai);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        (await Start(http, s.Url, "")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ai.Seen.ShouldBeEmpty();
    }
}
