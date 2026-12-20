using Polly;
using Polly.CircuitBreaker;
using Yarp.ReverseProxy.Forwarder;

namespace Faro.Gateway;

/// <summary>
/// Circuit breaker in front of the proxy (UC-202, ADR-023). When the API fails to answer (no connection, timeout, 502/503/504) several times in a row the circuit opens and the gateway
/// answers 503 problem+json at once, without waiting for a timeout on every request, until the break time passes and one probe goes through.
/// Circuit breaker delante del proxy (UC-202, ADR-023). Cuando la API no responde (sin conexión, timeout, 502/503/504) varias veces seguidas el circuito abre y el gateway responde 503
/// problem+json de inmediato, sin esperar un timeout en cada pedido, hasta que pasa el tiempo de corte y deja pasar una sonda.
/// </summary>
internal sealed class UpstreamBreakerMiddleware(RequestDelegate next, ResiliencePipeline pipeline)
{
    public const string ProblemType = "urn:faro:problem:upstream-unavailable";

    /// <summary>The pipeline: breaker only; timeouts are YARP's (route Timeout, cluster ActivityTimeout). / El pipeline: solo el breaker; los timeouts son de YARP.</summary>
    public static ResiliencePipeline CreatePipeline(GatewayOptions o, TimeProvider clock) => new ResiliencePipelineBuilder { TimeProvider = clock }
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = o.BreakerFailureRatio,
            MinimumThroughput = o.BreakerMinimumThroughput,
            SamplingDuration = TimeSpan.FromSeconds(o.BreakerSamplingSeconds),
            BreakDuration = TimeSpan.FromSeconds(o.BreakerBreakSeconds),
            ShouldHandle = new PredicateBuilder().Handle<UpstreamFailedException>(),
        })
        .Build();

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await pipeline.ExecuteAsync(async _ =>
            {
                await next(context).ConfigureAwait(false);
                // A browser that leaves (a page change, a cancelled request) is not the API failing: count it and the circuit opens on a healthy API, and every later call gets a 503 with no CORS headers (found in step 23, TD-86).
                // Un navegador que se va (cambio de página, pedido cancelado) no es la API fallando: si se cuenta, el circuito se abre con la API sana y los pedidos siguientes reciben un 503 sin cabeceras CORS (hallado en el paso 23, TD-86).
                if (context.RequestAborted.IsCancellationRequested)
                {
                    return;
                }

                if (context.Features.Get<IForwarderErrorFeature>() is not null || context.Response.StatusCode is 502 or 503 or 504)
                {
                    throw new UpstreamFailedException();
                }
            }).ConfigureAwait(false);
        }
        catch (UpstreamFailedException) when (!context.Response.HasStarted)
        {
            await WriteProblemAsync(context, "The API did not answer. / La API no respondió.").ConfigureAwait(false);
        }
        catch (UpstreamFailedException)
        {
            // The response already reached the client (a real 5xx from the API): nothing to rewrite. / La respuesta ya llegó al cliente (un 5xx real de la API): nada que reescribir.
        }
        catch (BrokenCircuitException) when (!context.Response.HasStarted)
        {
            context.Response.Headers.RetryAfter = "15";
            await WriteProblemAsync(context, "Circuit open: the API is not answering, try again soon. / Circuito abierto: la API no responde, probá de nuevo en un rato.").ConfigureAwait(false);
        }
    }

    private static Task WriteProblemAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return context.Response.WriteAsJsonAsync(
            new Microsoft.AspNetCore.Mvc.ProblemDetails { Status = 503, Title = "Service unavailable", Type = ProblemType, Detail = detail },
            options: null,
            contentType: "application/problem+json");
    }
}

/// <summary>Signals that the proxied call failed; the breaker counts it. / Indica que la llamada proxeada falló; el breaker la cuenta.</summary>
internal sealed class UpstreamFailedException : Exception
{
    public UpstreamFailedException()
        : base("The upstream did not answer. / El upstream no respondió.")
    {
    }

    public UpstreamFailedException(string message)
        : base(message)
    {
    }

    public UpstreamFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Breaker settings, section "Gateway". / Ajustes del breaker, sección "Gateway".</summary>
internal sealed class GatewayOptions
{
    public const string Section = "Gateway";

    public double BreakerFailureRatio { get; set; } = 0.5;

    public int BreakerMinimumThroughput { get; set; } = 5;

    public int BreakerSamplingSeconds { get; set; } = 10;

    public int BreakerBreakSeconds { get; set; } = 15;
}
