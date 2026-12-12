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
}
