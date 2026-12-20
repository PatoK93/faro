using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Yarp.ReverseProxy.Forwarder;

namespace Faro.Gateway.Tests;

/// <summary>
/// UC-201, UC-202, NFR-105, NFR-106: the gateway forwards without changing anything, and when the API stops answering it opens a circuit instead of waiting on every request.
/// UC-201, UC-202, NFR-105, NFR-106: el gateway reenvía sin cambiar nada y, cuando la API deja de responder, abre un circuito en lugar de esperar en cada pedido.
/// </summary>
public sealed class GatewayTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> Get(HttpClient http, string path) => http.GetAsync(new Uri(path, UriKind.Relative), Ct);

    [Fact]
    public async Task It_forwards_status_body_token_and_trace_to_the_api_unchanged()
    {
        HttpRequestMessage? seen = null;
        using var factory = new GatewayFactory(req =>
        {
            seen = req;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"id\":\"b1\"}", Encoding.UTF8, "application/json") });
        });
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/tenants/t1/bookings") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new("Bearer", "token-123");
        request.Headers.Add("X-Correlation-Id", "corr-1");
        request.Headers.Add("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");

        using var response = await http.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("{\"id\":\"b1\"}");
        seen.ShouldNotBeNull();
        seen.RequestUri!.AbsolutePath.ShouldBe("/api/v1/tenants/t1/bookings");
        seen.Headers.Authorization!.ToString().ShouldBe("Bearer token-123");
        seen.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("corr-1");
        seen.Headers.GetValues("traceparent").Single().ShouldContain("0af7651916cd43dd8448eb211c80319c"); // same trace, new span / mismo trace, otro span
    }

    [Theory]
    [InlineData("/mcp")]
    [InlineData("/health/ready")]
    [InlineData("/openapi/v1.json")]
    public async Task It_routes_the_mcp_server_and_the_ops_endpoints_to_the_api(string path)
    {
        string? reached = null;
        using var factory = new GatewayFactory(req =>
        {
            reached = req.RequestUri!.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var http = factory.CreateClient();

        (await Get(http, path)).StatusCode.ShouldBe(HttpStatusCode.OK);

        reached.ShouldBe(path);
    }

    [Fact]
    public async Task Its_own_liveness_answers_even_when_the_api_is_down()
    {
        using var factory = new GatewayFactory(_ => throw new HttpRequestException("api down"));
        using var http = factory.CreateClient();

        (await Get(http, "/_gateway/live")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task With_the_api_down_it_answers_503_problem_then_opens_the_circuit_then_recovers()
    {
        var calls = 0;
        var apiUp = false;
        using var factory = new GatewayFactory(_ =>
        {
            calls++;
            return apiUp ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) : throw new HttpRequestException("api down");
        });
        using var http = factory.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            using var down = await Get(http, "/api/v1/tenants");
            down.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            down.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
            JsonDocument.Parse(await down.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("type").GetString().ShouldBe("urn:faro:problem:upstream-unavailable");
        }

        calls.ShouldBe(3);

        // Circuit open: the gateway answers without calling the API. / Circuito abierto: el gateway responde sin llamar a la API.
        using var open = await Get(http, "/api/v1/tenants");
        open.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        open.Headers.RetryAfter.ShouldNotBeNull();
        calls.ShouldBe(3);

        apiUp = true;
        factory.Clock.Advance(TimeSpan.FromSeconds(16));
        (await Get(http, "/api/v1/tenants")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Get(http, "/api/v1/tenants")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_real_500_from_the_api_goes_through_untouched_and_does_not_open_the_circuit()
    {
        using var factory = new GatewayFactory(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("boom") }));
        using var http = factory.CreateClient();

        for (var i = 0; i < 6; i++)
        {
            using var response = await Get(http, "/api/v1/tenants");
            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
            (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("boom");
        }
    }

    [Fact]
    public async Task Requests_the_client_gives_up_on_do_not_open_the_circuit()
    {
        // A browser cancels a request when the page changes: that says nothing about the API. Six cancelled calls (the minimum is 3) must leave the circuit closed. / El navegador cancela un pedido al cambiar de página: no dice nada de la API. Seis cancelados (el mínimo es 3) dejan el circuito cerrado.
        var calls = 0;
        using var factory = new GatewayFactory(async req =>
        {
            calls++;
            await Task.Delay(Timeout.Infinite, req.Options.TryGetValue(new HttpRequestOptionsKey<CancellationToken>("ct"), out var t) ? t : Ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var http = factory.CreateClient();

        for (var i = 0; i < 6; i++)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await Should.ThrowAsync<OperationCanceledException>(() => http.GetAsync(new Uri("/api/v1/tenants", UriKind.Relative), cts.Token));
        }

        calls.ShouldBe(6); // every call reached the API: the circuit never opened / todas llegaron a la API: el circuito no se abrió
    }

    /// <summary>The gateway in memory, with the API replaced by a function and a frozen clock. / El gateway en memoria, con la API reemplazada por una función y reloj congelado.</summary>
    private sealed class GatewayFactory(Func<HttpRequestMessage, Task<HttpResponseMessage>> api) : WebApplicationFactory<Program>
    {
        public FakeTimeProvider Clock { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gateway:BreakerMinimumThroughput"] = "3",
                ["ReverseProxy:Clusters:api:HealthCheck:Passive:Enabled"] = "false", // so the count of calls is the breaker's, not the health policy's / para que el conteo de llamadas sea del breaker y no de la política de salud
            }));
            builder.ConfigureTestServices(s =>
            {
                s.RemoveAll<TimeProvider>();
                s.AddSingleton<TimeProvider>(Clock);
                s.RemoveAll<IForwarderHttpClientFactory>();
                s.AddSingleton<IForwarderHttpClientFactory>(new FakeApiClientFactory(api));
            });
        }
    }

    private sealed class FakeApiClientFactory(Func<HttpRequestMessage, Task<HttpResponseMessage>> api) : IForwarderHttpClientFactory
    {
        #pragma warning disable CA2000 // The invoker owns the handler and the forwarder disposes it. / El invoker posee el handler y el forwarder lo libera.
        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(new FuncHandler(api));
#pragma warning restore CA2000
    }

    private sealed class FuncHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> api) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Options.Set(new HttpRequestOptionsKey<CancellationToken>("ct"), cancellationToken); // lets a fake API see when the proxy cancels / deja que una API falsa vea cuándo el proxy cancela
        return api(request);
    }
    }
}
