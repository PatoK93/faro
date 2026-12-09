using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Faro.Api.Tests;

/// <summary>
/// Starts the whole API in memory with a frozen clock: Monday 2026-12-07 09:00 in Buenos Aires (12:00 UTC).
/// Arranca toda la API en memoria con reloj congelado: lunes 2026-12-07 09:00 en Buenos Aires (12:00 UTC).
/// </summary>
internal sealed class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly Dictionary<string, string?> _settings = new()
    {
        ["RateLimiting:PermitLimit"] = "1000",
        ["Expiration:SweepSeconds"] = "30",
        ["Seed:Enabled"] = "false",
    };

    public FakeTimeProvider Clock { get; } = new(Now);

    public ApiFactory With(string key, string value)
    {
        _settings[key] = value;
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(_settings));
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
        });
    }

    /// <summary>Creates tenant, location (Mon-Fri 08-20), a meeting room, a desk and a member.</summary>
    public async Task<Seed> SeedAsync(HttpClient http)
    {
        var tenant = await PostAsync<IdOnly>(http, "/api/v1/tenants", new { name = "Nido Cowork", currency = "Ars" });
        var t = $"/api/v1/tenants/{tenant.Id}";
        var location = await PostAsync<IdOnly>(http, $"{t}/locations", new
        {
            name = "Palermo",
            address = "Calle Falsa 123",
            timeZone = "America/Argentina/Buenos_Aires",
            openDays = new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday" },
            open = "08:00:00",
            close = "20:00:00",
        });
        var room = await PostAsync<IdOnly>(http, $"{t}/spaces", new { locationId = location.Id, name = "Room A", type = "MeetingRoom", capacity = 6, hourlyRate = 5000 });
        var booth = await PostAsync<IdOnly>(http, $"{t}/spaces", new { locationId = location.Id, name = "Booth 1", type = "PhoneBooth", capacity = 1, hourlyRate = 800 });
        var member = await PostAsync<IdOnly>(http, $"{t}/members", new { name = "Ana Prueba", email = "ana@example.test" });
        var member2 = await PostAsync<IdOnly>(http, $"{t}/members", new { name = "Beto Prueba", email = "beto@example.test" });
        return new Seed(tenant.Id, room.Id, booth.Id, member.Id, member2.Id);
    }

    public static async Task<T> PostAsync<T>(HttpClient http, string url, object body)
    {
        var response = await http.PostAsJsonAsync(url, body, Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    /// <summary>Request body for a booking tomorrow (Tuesday) at the given Buenos Aires hour.</summary>
    public static object Booking(Seed s, Guid spaceId, Guid memberId, int hour, int hours = 1) => new
    {
        memberId,
        spaceId,
        start = new DateTimeOffset(2026, 12, 8, hour, 0, 0, TimeSpan.FromHours(-3)),
        end = new DateTimeOffset(2026, 12, 8, hour + hours, 0, 0, TimeSpan.FromHours(-3)),
    };
}

internal sealed record IdOnly(Guid Id);

internal sealed record Seed(Guid Tenant, Guid Room, Guid Booth, Guid Member, Guid Member2)
{
    public string Url => $"/api/v1/tenants/{Tenant}";
}
