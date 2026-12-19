using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Faro.Api.Data;
using Faro.Api.Infrastructure;
using Faro.Messaging;
using Faro.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Respawn;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// Starts the whole API in memory with a frozen clock (Monday 2026-12-07 09:00 in Buenos Aires, 12:00 UTC) over its own
/// throwaway SQL Server database, created by the real migrations and dropped on dispose. A database per factory keeps
/// tests isolated (the sweeper works across tenants). The server comes from TestInfra (container, FARO_TEST_SQL or local).
/// Arranca toda la API en memoria con reloj congelado (lunes 2026-12-07 09:00 en Buenos Aires, 12:00 UTC) sobre su propia
/// base SQL Server descartable, creada con las migraciones reales y borrada al terminar. Una base por factory aísla los
/// tests (el barredor trabaja entre tenants). El servidor sale de TestInfra (contenedor, FARO_TEST_SQL o local).
/// </summary>
internal sealed class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static string SqlServer => TestInfra.SqlServer;

    private readonly string _database = "FaroTest_" + Guid.NewGuid().ToString("N");

    private readonly Dictionary<string, string?> _settings = new()
    {
        ["RateLimiting:PermitLimit"] = "100000",
        ["RateLimiting:AnonymousPermitLimit"] = "100000",
        ["Auth:Authority"] = TestTokens.Issuer,
        ["Auth:Audience"] = TestTokens.Audience,
        ["ServiceAuth:Key"] = ServiceKeyForTests,
        ["Jobs:Enabled"] = "false", // tests call OverdueSweepJob directly (SweepNowAsync) / los tests llaman a OverdueSweepJob directo
        ["Seed:Enabled"] = "false",
        ["Database:MigrateOnStartup"] = "true",
        ["Redis:Enabled"] = "false",
        ["Messaging:Transport"] = "InMemory", // replaced below by the shared broker object / reemplazado más abajo por el objeto broker compartido
        ["Messaging:OutboxPollMilliseconds"] = "20",
        ["Messaging:MaxDeliveryCount"] = "5",
        ["Messaging:AdminEndpoints"] = "true",
        ["Logging:LogLevel:Faro.Api.Security.PlatformAuditFilter"] = "Information", // the audit trail is read by a test / el rastro de auditoría lo lee un test
        ["Logging:LogLevel:Default"] = "Warning", // EF logs every SQL command at Information: megabytes per test run. / EF registra cada comando SQL en Information: megabytes por corrida.
    };

    /// <summary>The key the API and the Billing service of a factory share (UC-76). / La clave que comparten la API y el servicio de Facturación de una factory.</summary>
    public const string ServiceKeyForTests = "test-service-key-0123456789";

    public FakeTimeProvider Clock { get; } = new(Now);

    /// <summary>Runs the overdue sweep once, as Hangfire would. / Corre el barrido una vez, como lo haría Hangfire.</summary>
    public async Task SweepNowAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<OverdueSweepJob>().RunAsync(CancellationToken.None);
    }

    /// <summary>Runs the monthly fee job once, as Hangfire would (UC-214). / Corre el trabajo de cuota mensual una vez, como lo haría Hangfire (UC-214).</summary>
    public async Task RunMonthlyFeesNowAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MonthlyFeeJob>().RunAsync(CancellationToken.None);
    }

    /// <summary>
    /// A client that is a TenantAdmin of whatever tenant the URL names (and of a new one for POST /tenants): the default of the older tests, which exercise rules and not access.
    /// Un cliente que es TenantAdmin del tenant que nombre la URL (y de uno nuevo en POST /tenants): el valor por defecto de los tests anteriores, que prueban reglas y no accesos.
    /// </summary>
    public new HttpClient CreateClient() => CreateDefaultClient(new TestTokens.AutoAuth(Roles.TenantAdmin, null));

    /// <summary>A Member of the URL's tenant with the given member id. / Un Member del tenant de la URL con el id de miembro dado.</summary>
    public HttpClient CreateMemberClient(Guid memberId) => CreateDefaultClient(new TestTokens.AutoAuth(Roles.Member, memberId));

    /// <summary>An Operator of the URL's tenant. / Un Operator del tenant de la URL.</summary>
    public HttpClient CreateOperatorClient() => CreateDefaultClient(new TestTokens.AutoAuth(Roles.Operator, null));

    /// <summary>No credentials at all. / Sin credenciales.</summary>
    public HttpClient CreateAnonymousClient() => base.CreateClient();

    /// <summary>A client carrying exactly this token. / Un cliente con exactamente este token.</summary>
    public HttpClient CreateClientWithToken(string token)
    {
        var http = base.CreateClient();
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    /// <summary>The broker shared by the API and the Billing service of this factory; it can be taken down. / El broker compartido por la API y el servicio de Facturación de esta factory; se puede tirar abajo.</summary>
    public FlakyTransport Broker => _broker ??= new FlakyTransport(RealTransport ?? new InMemoryTransport());

    private FlakyTransport? _broker;

    /// <summary>A real broker (the Service Bus emulator) instead of the in-memory one. / Un broker real (el emulador de Service Bus) en lugar del de memoria.</summary>
    public IMessageTransport? RealTransport { get; init; }

    /// <summary>The Billing service, a second host with its own database. / El servicio de Facturación, un segundo host con su propia base.</summary>
    public BillingFactory Billing => _billing ??= new BillingFactory(Broker, SqlServer) { HonorIdempotencyKey = HonorIdempotencyKey };

    private BillingFactory? _billing;

    /// <summary>Replaces the HTTP handler the API uses to reach Billing (resilience tests). / Reemplaza el manejador HTTP que usa la API para llegar a Facturación (tests de resiliencia).</summary>
    public Func<HttpMessageHandler>? BillingHandler { get; init; }

    public bool HonorIdempotencyKey { get; init; } = true;

    /// <summary>Authority of a real identity provider (Keycloak): the API discovers its keys instead of trusting the test key. / Authority de un proveedor de identidad real (Keycloak): la API descubre sus claves en lugar de confiar en la clave de prueba.</summary>
    public string? RealAuthority { get; init; }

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

    /// <summary>
    /// Empties every table of the factory database with Respawn, keeping the schema and the migration history, so one running API serves many tests (step 7, gaps).
    /// Row-level security (UC-222) hides rows from a raw connection, so the connection raises the cross-tenant mark first, the way a job does.
    /// Vacía todas las tablas de la base de la factory con Respawn, conservando el esquema y el historial de migraciones, para que una API sirva a muchos tests (paso 7, gaps).
    /// La seguridad por fila (UC-222) oculta filas a una conexión cruda, así que la conexión levanta antes la marca entre tenants, como hace un job.
    /// </summary>
    public async Task ResetAsync()
    {
        _ = Server; // makes sure the host and its migrations ran / asegura que el host y sus migraciones corrieron
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.SqlServer,
            TablesToIgnore = [new Respawn.Graph.Table("__EFMigrationsHistory")],
            SchemasToExclude = ["security", "HangFire"],
        });
        await using (var mark = connection.CreateCommand())
        {
            mark.CommandText = "EXEC sp_set_session_context NCrossTenant, 1";
            await mark.ExecuteNonQueryAsync();
        }

        await _respawner.ResetAsync(connection);
    }

    private Respawner? _respawner;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _billing?.Dispose();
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

    /// <summary>Stands in for faro-ai (Python) on the typed client; without it the call fails like a service that is down. / Reemplaza a faro-ai en el cliente tipado; sin él la llamada falla como un servicio caído.</summary>
    public Func<HttpMessageHandler>? AiHandler { get; set; }

    private sealed class DownHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => throw new HttpRequestException("faro-ai is down");
    }

    public ApiFactory With(string key, string value)
    {
        _settings[key] = value;
        return this;
    }

    /// <summary>
    /// Starts the Billing service BEFORE the API host is built, never inside it: two hosts built one within the other confuse the host-capture of the test
    /// framework and wire a host to the wrong database.
    /// Arranca el servicio de Facturación ANTES de construir el host de la API, nunca dentro: dos hosts construidos uno dentro del otro confunden la captura de
    /// host del framework de tests y conectan un host con la base equivocada.
    /// </summary>
    protected override IHost CreateHost(IHostBuilder builder)
    {
        lock (HostBuild)
        {
            _ = Billing.Server;
            return base.CreateHost(builder);
        }
    }

    /// <summary>
    /// Hosts are built one at a time in the whole test process. The framework finds the host an entry point builds through a process-wide listener, so two
    /// hosts built at once can swap configuration (one API ends up on another test's broker and database).
    /// Los hosts se construyen de a uno en todo el proceso de tests. El framework encuentra el host que construye un punto de entrada con un oyente global del
    /// proceso, así que dos hosts construidos a la vez pueden intercambiar configuración (una API termina en el broker y la base de otro test).
    /// </summary>
    internal static readonly Lock HostBuild = new();

    /// <summary>Messages the API logged about platform access (BR-63), so a test can read the audit trail. / Mensajes que la API registró sobre el acceso de plataforma (BR-63), para que un test lea el rastro de auditoría.</summary>
    internal PlatformLogProvider PlatformLog { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _settings["ConnectionStrings:Faro"] = ConnectionString;
        if (RealAuthority is not null)
        {
            _settings["Auth:Authority"] = RealAuthority;
        }

        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(_settings));
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<ILoggerProvider>(PlatformLog); // registered after Program's ClearProviders so it is not cleared / registrado después del ClearProviders de Program para que no se borre
            // Trust the test key instead of fetching the provider's keys (no network, no Keycloak). / Confiar en la clave de prueba en lugar de pedir las del proveedor (sin red, sin Keycloak).
            s.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                if (RealAuthority is not null)
                {
                    return;
                }

                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.PublicKey);
                o.Configuration = configuration;
                o.ConfigurationManager = new Microsoft.IdentityModel.Protocols.StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                o.TokenValidationParameters.ValidIssuer = TestTokens.Issuer;
            });
            if (_settings.GetValueOrDefault("Jobs:Enabled") != "true")
            {
                // No Hangfire server unless the test asks for it: the tests call the job directly. / Sin servidor de Hangfire salvo que el test lo pida: los tests llaman al trabajo directo.
                foreach (var d in s.Where(d => d.ServiceType == typeof(IHostedService) && (d.ImplementationFactory?.Method.DeclaringType?.Assembly.GetName().Name == "Hangfire.AspNetCore" || d.ImplementationType?.Assembly.GetName().Name == "Hangfire.AspNetCore")).ToList())
                {
                    s.Remove(d);
                }
            }

            s.RemoveAll<IMessageTransport>();
            s.AddSingleton<IMessageTransport>(Broker);
            s.AddHttpClient<BillingClient>().ConfigurePrimaryHttpMessageHandler(() => BillingHandler?.Invoke() ?? Billing.Server.CreateHandler());
            s.AddHttpClient<Faro.Ai.Client.IFaroAiClient, Faro.Ai.Client.FaroAiClient>().ConfigurePrimaryHttpMessageHandler(() => AiHandler?.Invoke() ?? new DownHandler());
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(Clock);
            if (Cache is not null)
            {
                s.RemoveAll<IAvailabilityCache>();
                s.AddSingleton(Cache);
            }
        });
    }

    /// <summary>Asks to confirm and waits for the saga to finish: the booking leaves AwaitingPayment. Returns the booking as it ends. / Pide confirmar y espera a que la saga termine: la reserva sale de AwaitingPayment. Devuelve la reserva como queda.</summary>
    public static async Task<JsonElement> ConfirmAsync(HttpClient http, string tenantUrl, Guid bookingId, string paymentStatusToLeave = "AwaitingPayment")
    {
        var response = await http.PostAsync($"{tenantUrl}/bookings/{bookingId}/confirm", null);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Accepted);
        return await WaitForAsync(http, $"{tenantUrl}/bookings/{bookingId}", b => b.GetProperty("paymentStatus").GetString() != paymentStatusToLeave);
    }

    /// <summary>Polls a booking until <paramref name="done"/> holds; fails after <paramref name="seconds"/>. / Consulta una reserva hasta que se cumpla <paramref name="done"/>; falla tras <paramref name="seconds"/>.</summary>
    public static async Task<JsonElement> WaitForAsync(HttpClient http, string url, Func<JsonElement, bool> done, int seconds = 60)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        JsonElement last = default;
        while (DateTime.UtcNow < until)
        {
            last = await http.GetFromJsonAsync<JsonElement>(url, Json);
            if (done(last))
            {
                return last;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException($"Condition not met in {seconds}s. Last state: {last}");
    }

    /// <summary>Like <see cref="SeedAsync"/> but with no VAT and one space at <paramref name="hourlyRate"/>, so the total of a one-hour booking is exactly that rate (the fictional provider reads the cents). / Como <see cref="SeedAsync"/> pero sin IVA y con un espacio a <paramref name="hourlyRate"/>, así el total de una reserva de una hora es exactamente esa tarifa (el proveedor ficticio lee los centavos).</summary>
    public async Task<Seed> SeedPricedAsync(HttpClient http, decimal hourlyRate)
    {
        var tenant = await PostAsync<IdOnly>(http, "/api/v1/tenants", new { name = "Nido Cowork", currency = "Ars", vatRate = 0 });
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
        var room = await PostAsync<IdOnly>(http, $"{t}/spaces", new { locationId = location.Id, name = "Room A", type = "MeetingRoom", capacity = 6, hourlyRate });
        var member = await PostAsync<IdOnly>(http, $"{t}/members", new { name = "Ana Prueba", email = "ana@example.test" });
        var member2 = await PostAsync<IdOnly>(http, $"{t}/members", new { name = "Beto Prueba", email = "beto@example.test" });
        return new Seed(tenant.Id, room.Id, room.Id, member.Id, member2.Id);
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

/// <summary>Keeps the "Platform access" log lines in memory. / Guarda en memoria las líneas de log "Platform access".</summary>
internal sealed class PlatformLogProvider : ILoggerProvider
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new();

    public IReadOnlyList<string> Lines => [.. _lines];

    public ILogger CreateLogger(string categoryName) => new Capture(_lines);

    public void Dispose()
    {
    }

    private sealed class Capture(System.Collections.Concurrent.ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (text.StartsWith("Platform access:", StringComparison.Ordinal))
            {
                lines.Enqueue(text);
            }
        }
    }
}
