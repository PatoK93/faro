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

        public FaroAgentService Agent(IChatClient model) =>
            new(model, new McpToolSource(_http, new Uri("http://localhost/mcp")), new FakeTimeProvider());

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
