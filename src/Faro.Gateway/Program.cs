using Faro.Gateway;
using Faro.Observability;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

// Faro.Gateway (step 25, ADR-023): the single door in front of the API and the MCP server, built with YARP. It routes and protects; it does not authenticate or touch the tenant (BR-60, BR-61 stay in the API).
// Faro.Gateway (paso 25, ADR-023): la puerta única delante de la API y del servidor MCP, hecha con YARP. Enruta y protege; no autentica ni toca el tenant (BR-60, BR-61 siguen en la API).
var builder = WebApplication.CreateBuilder(args);
builder.AddFaroTelemetry("faro-gateway"); // traces and metrics by OTLP, same as the API (step 14) / trazas y métricas por OTLP, igual que la API (paso 14)
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddOptions<GatewayOptions>().BindConfiguration(GatewayOptions.Section);
builder.Services.AddSingleton(sp => UpstreamBreakerMiddleware.CreatePipeline(sp.GetRequiredService<IOptions<GatewayOptions>>().Value, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddRequestTimeouts(); // YARP route "Timeout" needs it / el "Timeout" de la ruta de YARP lo necesita
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();

builder.WebHost.ConfigureKestrel(k => k.AddServerHeader = false); // do not announce the web server (API8, same as the API) / no anunciar el servidor web (API8, igual que la API)

var app = builder.Build();
app.UseExceptionHandler();
app.UseRequestTimeouts();

// The gateway's own liveness: it never looks at the API (the API has its own /health). / La liveness del propio gateway: nunca mira a la API.
app.MapHealthChecks("/_gateway/live");
app.MapReverseProxy(proxy => proxy.UseMiddleware<UpstreamBreakerMiddleware>());

await app.RunAsync().ConfigureAwait(false);

/// <summary>Entry point marker so tests can start the app in memory. / Marca del punto de entrada para arrancar la app en memoria en los tests.</summary>
internal partial class Program
{
}
