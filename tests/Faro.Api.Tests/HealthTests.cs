using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-82, NFR-32: liveness and readiness are different questions. Liveness never looks at dependencies; readiness fails when one is down.
/// UC-82, NFR-32: liveness y readiness son preguntas distintas. Liveness nunca mira dependencias; readiness falla cuando una cae.
/// </summary>
public sealed class HealthTests
{
    [Fact]
    public async Task Live_and_ready_answer_without_a_token_when_the_database_is_up()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateAnonymousClient();

        (await http.GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await http.GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_failing_dependency_makes_readiness_fail_but_not_liveness()
    {
        using var factory = new ApiFactory();
        using var down = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddHealthChecks().AddCheck("dependency-down", () => HealthCheckResult.Unhealthy("down"), tags: ["ready"])));
        using var http = down.CreateClient();

        (await http.GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await http.GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>UC-104: the post-deploy smoke test reads the running version without a token. / La prueba de humo lee la versión sin token.</summary>
    [Fact]
    public async Task Version_answers_without_a_token()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateAnonymousClient();

        var response = await http.GetAsync("/version");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).ShouldContain("\"version\":");
    }
}
