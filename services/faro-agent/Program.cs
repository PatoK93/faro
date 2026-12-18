using Faro.Agent;
using Faro.Observability;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OllamaSharp;
using StackExchange.Redis;

// faro-agent (step 25, ADR-026): an agent built with Microsoft Agent Framework that operates Faro through its MCP server. It only asks and proposes; Faro decides and enforces every rule.
// faro-agent (paso 25, ADR-026): un agente hecho con Microsoft Agent Framework que opera Faro por su servidor MCP. Solo pregunta y propone; Faro decide y hace cumplir cada regla.
var builder = WebApplication.CreateBuilder(args);
builder.AddFaroTelemetry("faro-agent");
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();

// Model: local Ollama by default (free, premise 16/17). Anything that is an IChatClient can replace it. / Modelo: Ollama local por defecto (gratis, premisas 16 y 17). Cualquier IChatClient lo puede reemplazar.
builder.Services.TryAddSingleton<IChatClient>(sp =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    return new OllamaApiClient(new Uri(cfg["Agent:OllamaUrl"] ?? "http://localhost:11434"), cfg["Agent:Model"] ?? "qwen3:8b");
});
builder.Services.AddHttpClient<IFaroToolSource>((sp, http) => http.Timeout = TimeSpan.FromSeconds(60))
    .AddTypedClient<IFaroToolSource>((http, sp) => new McpToolSource(http, new Uri(sp.GetRequiredService<IConfiguration>()["Faro:McpUrl"] ?? "http://localhost:5080/mcp")));
// Conversations: Redis when Agent:RedisConnectionString is set (every replica sees them, TD-67); in memory otherwise. / Conversaciones: en Redis si hay Agent:RedisConnectionString (todas las réplicas las ven); si no, en memoria.
builder.Services.AddSingleton<IConversationStore>(sp =>
    sp.GetRequiredService<IConfiguration>()["Agent:RedisConnectionString"] is { Length: > 0 } redis
        ? new RedisConversationStore(ConnectionMultiplexer.Connect(redis))
        : new InMemoryConversationStore(sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<FaroAgentService>();

var app = builder.Build();
app.UseExceptionHandler();

app.MapGet("/health/live", () => Results.Ok());
var agent = app.MapGroup("/agent");
agent.MapPost("/run", async (RunRequest body, HttpContext http, FaroAgentService svc, CancellationToken ct) =>
    Bearer(http) is { } token ? await Guard(() => svc.RunAsync(token, body.ThreadId, body.Message, ct)).ConfigureAwait(false) : Results.Unauthorized());
agent.MapPost("/approve", async (ApproveRequest body, HttpContext http, FaroAgentService svc, CancellationToken ct) =>
    Bearer(http) is { } token ? await Guard(() => svc.DecideAsync(token, body.ThreadId, body.ApprovalId, body.Approved, ct)).ConfigureAwait(false) : Results.Unauthorized());

await app.RunAsync().ConfigureAwait(false);

static string? Bearer(HttpContext http) =>
    http.Request.Headers.Authorization.ToString() is { Length: > 7 } h && h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h[7..] : null;

static async Task<IResult> Guard(Func<Task<AgentReply>> work)
{
    try
    {
        return Results.Ok(await work().ConfigureAwait(false));
    }
    catch (KeyNotFoundException ex)
    {
        return Results.NotFound(new { error = ex.Message });
    }
    catch (RedisException)
    {
        return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Conversation store unavailable / Almacén de conversaciones no disponible");
    }
    catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
    {
        return Results.StatusCode((int)ex.StatusCode);
    }
}

namespace Faro.Agent
{
    internal sealed record RunRequest(string Message, string? ThreadId);

    internal sealed record ApproveRequest(string ThreadId, string ApprovalId, bool Approved);
}

/// <summary>Entry point marker so tests can start the app in memory. / Marca del punto de entrada para arrancar la app en memoria en los tests.</summary>
internal partial class Program
{
}
