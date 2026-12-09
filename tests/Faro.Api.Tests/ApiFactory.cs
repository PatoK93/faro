using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Faro.Api.Data;
using Faro.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Faro.Api.Tests;

/// <summary>
/// Starts the whole API in memory with a frozen clock (Monday 2026-12-07 09:00 in Buenos Aires, 12:00 UTC) over its own
/// throwaway SQL Server database, created by the real migrations and dropped on dispose. A database per factory keeps
/// tests isolated (the sweeper works across tenants). The server comes from FARO_TEST_SQL (default: local, Windows login).
/// Arranca toda la API en memoria con reloj congelado (lunes 2026-12-07 09:00 en Buenos Aires, 12:00 UTC) sobre su propia
/// base SQL Server descartable, creada con las migraciones reales y borrada al terminar. Una base por factory aísla los
/// tests (el barredor trabaja entre tenants). El servidor sale de FARO_TEST_SQL (por defecto: local, login de Windows).
/// </summary>
internal sealed class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly string SqlServer =
        Environment.GetEnvironmentVariable("FARO_TEST_SQL") ?? "Server=localhost;Integrated Security=true;TrustServerCertificate=true";

    private readonly string _database = "FaroTest_" + Guid.NewGuid().ToString("N");

    private readonly Dictionary<string, string?> _settings = new()
    {
        ["RateLimiting:PermitLimit"] = "1000",
        ["Expiration:SweepSeconds"] = "30",
        ["Seed:Enabled"] = "false",
        ["Database:MigrateOnStartup"] = "true",
        ["Redis:Enabled"] = "false",
        ["Logging:LogLevel:Default"] = "Warning", // EF logs every SQL command at Information: megabytes per test run. / EF registra cada comando SQL en Information: megabytes por corrida.
    };

    public FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>Replaces the availability cache (default: none). / Reemplaza la caché de disponibilidad (por defecto: ninguna).</summary>
    public IAvailabilityCache? Cache { get; init; }

    public string ConnectionString => $"{SqlServer};Database={_database}";

    /// <summary>Runs code against the factory's database, scoped to one tenant. / Corre código contra la base de la factory, acotado a un tenant.</summary>
    public async Task<T> InDbAsync<T>(Guid tenant, Func<FaroDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FaroDbContext>();
        db.UseTenant(tenant);
        return await work(db);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            SqlConnection.ClearAllPools();
            using var master = new SqlConnection(SqlServer);
            master.Open();
            using var cmd = master.CreateCommand();
#pragma warning disable CA2100 // The name is a GUID we generated, not user input. / El nombre es un GUID generado por nosotros.
            cmd.CommandText = $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END";
#pragma warning restore CA2100
            cmd.ExecuteNonQuery();
        }
    }

    public ApiFactory With(string key, string value)
    {
        _settings[key] = value;
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _settings["ConnectionStrings:Faro"] = ConnectionString;
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(_settings));
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
            if (Cache is not null)
            {
                s.RemoveAll<IAvailabilityCache>();
                s.AddSingleton(Cache);
            }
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
