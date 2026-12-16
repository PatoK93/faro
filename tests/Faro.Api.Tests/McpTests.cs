using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-136, NFR-68, NFR-72: the MCP server (/mcp) of the API. Tenant and member come from the token; the same Idempotency-Key never creates a second booking.
/// El servidor MCP de la API: tenant y miembro salen del token; la misma clave de idempotencia nunca crea una segunda reserva.
/// </summary>
public sealed class McpTests
{
    private static async Task<JsonElement> RpcAsync(HttpClient http, string method, object? parameters = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters ?? new { } }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await http.SendAsync(request);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync();
        var json = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("data:", StringComparison.Ordinal))?[5..].Trim() ?? text;
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static Task<JsonElement> CallAsync(HttpClient http, string tool, object arguments) => RpcAsync(http, "tools/call", new { name = tool, arguments });

    [Fact]
    public async Task Needs_a_token()
    {
        using var factory = new ApiFactory();
        using var anonymous = factory.CreateAnonymousClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        (await anonymous.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Lists_the_two_tools_and_marks_only_create_booking_as_having_effects()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var tools = (await RpcAsync(http, "tools/list")).GetProperty("result").GetProperty("tools").EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!);
        tools.Keys.ShouldBe(["check_availability", "create_booking"], ignoreOrder: true);
        tools["check_availability"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean().ShouldBeTrue();
        tools["create_booking"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Reads_availability_of_the_tokens_tenant_without_being_told_the_tenant()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        using var member = factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Member, s.Member));

        var result = (await CallAsync(member, "check_availability", new { date = "2026-12-08", durationMinutes = 60, type = "MeetingRoom" })).GetProperty("result");
        result.TryGetProperty("isError", out var isError).ShouldBeFalse(isError.ToString());
        var spaces = result.GetProperty("structuredContent").GetProperty("spaces");
        spaces.GetArrayLength().ShouldBe(1);
        spaces[0].GetProperty("spaceName").GetString().ShouldBe("Room A");
        spaces[0].GetProperty("slots").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Creates_the_booking_for_the_member_of_the_token_and_a_repeated_key_creates_no_second_one()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        using var member = factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Member, s.Member));
        var args = new { spaceId = s.Room, start = "2026-12-08T13:00:00+00:00", end = "2026-12-08T14:00:00+00:00", attendees = 2, idempotencyKey = "thread-1" };

        var first = (await CallAsync(member, "create_booking", args)).GetProperty("result").GetProperty("structuredContent");
        first.GetProperty("status").GetString().ShouldBe("Pending");
        first.GetProperty("replayed").GetBoolean().ShouldBeFalse();
        var second = (await CallAsync(member, "create_booking", args)).GetProperty("result").GetProperty("structuredContent");
        second.GetProperty("replayed").GetBoolean().ShouldBeTrue();
        second.GetProperty("bookingId").GetGuid().ShouldBe(first.GetProperty("bookingId").GetGuid());

        var list = await member.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings", ApiFactory.Json);
        list.GetProperty("items").GetArrayLength().ShouldBe(1);
        list.GetProperty("items")[0].GetProperty("memberId").GetGuid().ShouldBe(s.Member);
    }

    [Fact]
    public async Task A_token_without_a_member_cannot_book_and_the_error_comes_back_as_a_tool_error()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        using var staff = factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, Roles.Operator));
        var result = (await CallAsync(staff, "create_booking", new { spaceId = s.Room, start = "2026-12-08T13:00:00+00:00", end = "2026-12-08T14:00:00+00:00", attendees = 1, idempotencyKey = "k" })).GetProperty("result");
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
    }
}
