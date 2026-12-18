#pragma warning disable CA2000, CA1812 // Test doubles: the service owns the model; StubTools is created by the MCP server. / Dobles de prueba: el servicio posee el modelo; StubTools lo crea el servidor MCP.
using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ModelContextProtocol.Server;
using Shouldly;
using Testcontainers.Redis;

namespace Faro.Agent.Tests;

/// <summary>
/// UC-205, NFR-108: the agent reads freely, never books without a person's yes on the exact values, and a conversation belongs to the token that started it.
/// The model is scripted and Faro's MCP server is a stand-in with the same two tools and annotations, so nothing here needs a real model.
/// UC-205, NFR-108: el agente lee libremente, nunca reserva sin el sí de una persona sobre los valores exactos, y la conversación es del token que la empezó.
/// El modelo está guionado y el servidor MCP de Faro es un doble con las mismas dos herramientas y anotaciones, así que nada necesita un modelo real.
/// </summary>
public sealed class AgentTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_reads_availability_on_its_own_but_stops_before_booking_and_forwards_the_token_untouched()
    {
        await using var faro = await FakeFaro.StartAsync();
        var service = faro.Agent(ScriptedModel.BookingFlow());

        var reply = await service.RunAsync("tok-ana", null, "Book me a room tomorrow at 10", Ct);

        FakeFaro.Availability.ShouldBe(1);
        FakeFaro.BookingLog.ShouldBeEmpty(); // not executed: it waits for a person / no se ejecutó: espera a una persona
        reply.Approvals.Count.ShouldBe(1);
        reply.Approvals[0].Tool.ShouldBe("create_booking");
        reply.Approvals[0].Arguments["idempotencyKey"]!.ToString().ShouldBe("k-1");
        faro.AuthorizationHeaders.ShouldAllBe(h => h == "Bearer tok-ana");
    }

    [Fact]
    public async Task After_a_yes_it_books_exactly_what_was_proposed_once()
    {
        await using var faro = await FakeFaro.StartAsync();
        var service = faro.Agent(ScriptedModel.BookingFlow());
        var first = await service.RunAsync("tok-ana", null, "Book me a room", Ct);

        var done = await service.DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: true, Ct);

        FakeFaro.BookingLog.Count.ShouldBe(1);
        FakeFaro.BookingLog[0].ShouldBe(("k-1", 4));
        done.Approvals.ShouldBeEmpty();
        done.Text.ShouldContain("Booked");
    }

    [Fact]
    public async Task After_a_no_nothing_is_booked()
    {
        await using var faro = await FakeFaro.StartAsync();
        var service = faro.Agent(ScriptedModel.BookingFlow());
        var first = await service.RunAsync("tok-ana", null, "Book me a room", Ct);

        await service.DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: false, Ct);

        FakeFaro.BookingLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_token_cannot_answer_or_continue_a_conversation()
    {
        await using var faro = await FakeFaro.StartAsync();
        var service = faro.Agent(ScriptedModel.BookingFlow());
        var first = await service.RunAsync("tok-ana", null, "Book me a room", Ct);

        await Should.ThrowAsync<KeyNotFoundException>(() => service.DecideAsync("tok-eve", first.ThreadId, first.Approvals[0].Id, approved: true, Ct));
        await Should.ThrowAsync<KeyNotFoundException>(() => service.RunAsync("tok-eve", first.ThreadId, "hi", Ct));
        FakeFaro.BookingLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task Another_replica_can_answer_the_approval_because_the_conversation_is_in_the_shared_store()
    {
        await using var faro = await FakeFaro.StartAsync();
        var store = new InMemoryConversationStore(new FakeTimeProvider());
        var first = await faro.Agent(ScriptedModel.BookingFlow(), store).RunAsync("tok-ana", null, "Book me a room", Ct);

        // A different service instance (another replica) with the same store and a model that only has the last line of the script. / Otra instancia (otra réplica) con el mismo almacén y un modelo que solo tiene la última línea del guion.
        var other = faro.Agent(ScriptedModel.Final(), store);
        var done = await other.DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: true, Ct);

        FakeFaro.BookingLog.Count.ShouldBe(1);
        FakeFaro.BookingLog[0].ShouldBe(("k-1", 4));
        done.Text.ShouldContain("Booked");
    }

    [Fact]
    public async Task An_approval_answers_only_once_and_a_conversation_nobody_touches_expires()
    {
        await using var faro = await FakeFaro.StartAsync();
        var clock = new FakeTimeProvider();
        var service = faro.Agent(ScriptedModel.BookingFlow(), new InMemoryConversationStore(clock));
        var first = await service.RunAsync("tok-ana", null, "Book me a room", Ct);
        await service.DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: true, Ct);

        await Should.ThrowAsync<KeyNotFoundException>(() => service.DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: true, Ct));
        FakeFaro.BookingLog.Count.ShouldBe(1); // a repeated yes does not book twice / un sí repetido no reserva dos veces

        clock.Advance(TimeSpan.FromMinutes(11));
        await Should.ThrowAsync<KeyNotFoundException>(() => service.RunAsync("tok-ana", first.ThreadId, "hi", Ct));
    }

    [Fact]
    public async Task The_redis_store_keeps_the_conversation_for_another_replica_and_lets_it_expire()
    {
        await using var redis = new RedisBuilder("redis:7").Build();
        await redis.StartAsync(Ct);
        using var mux = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString());
        var store = new RedisConversationStore(mux);
        await using var faro = await FakeFaro.StartAsync();
        var first = await faro.Agent(ScriptedModel.BookingFlow(), store).RunAsync("tok-ana", null, "Book me a room", Ct);

        var done = await faro.Agent(ScriptedModel.Final(), new RedisConversationStore(mux)).DecideAsync("tok-ana", first.ThreadId, first.Approvals[0].Id, approved: true, Ct);

        done.Text.ShouldContain("Booked");
        await store.SetAsync("short", "{}", TimeSpan.FromMilliseconds(200), Ct);
        await Task.Delay(500, Ct);
        (await store.GetAsync("short", Ct)).ShouldBeNull();
    }

    /// <summary>
    /// TD-69: the same flow with a REAL local model (Ollama), to prove the tool calling and the approval stop outside the script. It is skipped when no Ollama answers; set FARO_TEST_OLLAMA_URL and FARO_TEST_OLLAMA_MODEL to choose them.
    /// A model is not deterministic, so only the safety rule is asserted hard: nothing is booked without a yes, and the model did read availability.
    /// TD-69: el mismo flujo con un modelo local REAL (Ollama), para probar la llamada a herramientas y el freno de aprobación fuera del guion. Se omite si no responde ningún Ollama.
    /// Un modelo no es determinista, así que solo se afirma fuerte la regla de seguridad: nada se reserva sin un sí, y el modelo leyó la disponibilidad.
    /// </summary>
    [Fact]
    public async Task A_real_local_model_reads_availability_and_never_books_without_a_yes()
    {
        var url = Environment.GetEnvironmentVariable("FARO_TEST_OLLAMA_URL") ?? "http://localhost:11434";
        var model = Environment.GetEnvironmentVariable("FARO_TEST_OLLAMA_MODEL") ?? "gemma4:12b";
        using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var up = false;
        try
        {
            up = (await probe.GetStringAsync(new Uri(url + "/api/tags"), Ct)).Contains(model, StringComparison.Ordinal);
        }
#pragma warning disable CA1031 // Any failure means "no Ollama here": the test is skipped. / Cualquier falla significa «no hay Ollama»: el test se omite.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        Assert.SkipUnless(up, $"No Ollama with model {model} at {url}. / No hay Ollama con el modelo {model} en {url}.");
        await using var faro = await FakeFaro.StartAsync();
        using var ollamaHttp = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(8) }; // a 12B model on CPU is slow to load / un modelo de 12B en CPU tarda en cargar
        using var chat = new OllamaSharp.OllamaApiClient(ollamaHttp, model);
        var service = faro.Agent(chat);

        var reply = await service.RunAsync("tok-ana", null,
            "Book a MeetingRoom for 4 people on 2026-12-19 at 10:00 for 60 minutes. First check availability, then book the free slot with idempotencyKey k-1.", Ct);

        FakeFaro.Availability.ShouldBeGreaterThan(0);
        FakeFaro.BookingLog.ShouldBeEmpty(); // whatever the model decided, the booking waits for a person / lo que decida el modelo, la reserva espera a una persona
        if (reply.Approvals.Count > 0)
        {
            reply.Approvals[0].Tool.ShouldBe("create_booking");
        }
    }

    /// <summary>Faro's MCP server as a test double: same tool names and read-only annotations. / El servidor MCP de Faro como doble: mismos nombres de herramientas y anotaciones.</summary>
    private sealed class FakeFaro : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _http;

        private FakeFaro(WebApplication app, HttpClient http)
        {
            _app = app;
            _http = http;
        }

        public static int Availability;

        public static readonly List<(string Key, int Attendees)> BookingLog = [];

        public List<string> AuthorizationHeaders { get; private set; } = [];

        public static async Task<FakeFaro> StartAsync()
        {
            Availability = 0;
            BookingLog.Clear();
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<StubTools>();
            var app = builder.Build();
            var headers = new List<string>();
            app.Use(async (ctx, next) =>
            {
                headers.Add(ctx.Request.Headers.Authorization.ToString());
                await next(ctx);
            });
            app.MapMcp("/mcp");
            await app.StartAsync();
            var faro = new FakeFaro(app, app.GetTestClient());
            faro.AuthorizationHeaders = headers;
            return faro;
        }

        public FaroAgentService Agent(IChatClient model, IConversationStore? store = null) =>
            new(model, new McpToolSource(_http, new Uri("http://localhost/mcp")), store ?? new InMemoryConversationStore(new FakeTimeProvider()));

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _app.DisposeAsync();
        }
    }

    [McpServerToolType]
    private sealed class StubTools
    {
        [McpServerTool(Name = "check_availability", ReadOnly = true, Destructive = false), Description("Free slots (read only).")]
        public static string CheckAvailability(string date, int durationMinutes, string type)
        {
            Interlocked.Increment(ref FakeFaro.Availability);
            return "[{\"spaceId\":\"11111111-1111-1111-1111-111111111111\",\"start\":\"10:00\"}]";
        }

        [McpServerTool(Name = "create_booking", ReadOnly = false, Destructive = false, Idempotent = true), Description("Creates a booking (has effects).")]
        public static string CreateBooking(string spaceId, int attendees, string idempotencyKey)
        {
            FakeFaro.BookingLog.Add((idempotencyKey, attendees));
            return "{\"status\":\"Pending\"}";
        }
    }

    /// <summary>A model that follows a script: first it asks for availability, then proposes the booking, then says it is done. / Un modelo que sigue un guion: primero pide disponibilidad, luego propone la reserva y después dice que terminó.</summary>
    private sealed class ScriptedModel(Queue<ChatMessage> script) : IChatClient
    {
        public static ScriptedModel BookingFlow() => new(new Queue<ChatMessage>(
        [
            Call("c1", "check_availability", new() { ["date"] = "2026-12-08", ["durationMinutes"] = 60, ["type"] = "MeetingRoom" }),
            Call("c2", "create_booking", new() { ["spaceId"] = "11111111-1111-1111-1111-111111111111", ["attendees"] = 4, ["idempotencyKey"] = "k-1" }),
            new ChatMessage(ChatRole.Assistant, "Booked it. / Reservado."),
        ]));

        public static ScriptedModel Final() => new(new Queue<ChatMessage>([new ChatMessage(ChatRole.Assistant, "Booked it. / Reservado.")]));

        private static ChatMessage Call(string id, string name, Dictionary<string, object?> args) =>
            new(ChatRole.Assistant, [new FunctionCallContent(id, name, args)]);

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse(script.Count > 0 ? script.Dequeue() : new ChatMessage(ChatRole.Assistant, "Done.")));

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
