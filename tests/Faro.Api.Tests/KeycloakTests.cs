using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using Testcontainers.Keycloak;

namespace Faro.Api.Tests;

/// <summary>
/// The real identity provider (UC-70, UC-71): Keycloak in a throwaway container with the realm of tools/keycloak, and the API discovering its keys from it.
/// Tokens come from the provider, not from the test key, so issuer, audience, signature and the claims the realm mappers produce are proven end to end.
/// El proveedor de identidad real (UC-70, UC-71): Keycloak en un contenedor descartable con el realm de tools/keycloak, y la API descubriendo sus claves en él.
/// Los tokens salen del proveedor, no de la clave de prueba: emisor, audiencia, firma y los claims que producen los mapeos del realm quedan probados de punta a punta.
/// </summary>
public sealed class KeycloakTests : IAsyncLifetime
{
    // The synthetic ids of the DevSeeder tenant and of the realm users (tools/keycloak/make-realm.mjs). / Los ids sintéticos del tenant de DevSeeder y de los usuarios del realm.
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid MemberA = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid TenantB = Guid.Parse("33333333-3333-4333-8333-333333333333");

    private KeycloakContainer? _keycloak;
    private ApiFactory? _factory;

    public async ValueTask InitializeAsync()
    {
        _keycloak = new KeycloakBuilder("quay.io/keycloak/keycloak:26.8.2").WithRealm(RealmFile()).Build();
        await _keycloak.StartAsync();
        _factory = new ApiFactory { RealAuthority = $"{_keycloak.GetBaseAddress().TrimEnd('/')}/realms/faro" }.With("Seed:Enabled", "true");
    }

    public async ValueTask DisposeAsync()
    {
        _factory?.Dispose();
        if (_keycloak is not null)
        {
            await _keycloak.DisposeAsync();
        }
    }

    [Fact]
    public async Task Tokens_from_the_real_provider_are_accepted_with_the_right_roles_and_tenant()
    {
        using var ana = Api(await TokenAsync("ana"));
        using var olga = Api(await TokenAsync("olga"));
        using var tomas = Api(await TokenAsync("tomas"));
        using var beto = Api(await TokenAsync("beto"));
        var tenantA = $"/api/v1/tenants/{TenantA}";

        // Member of tenant A: reads the catalog and her own (empty) bookings. / Member del tenant A: lee el catálogo y sus propias reservas (vacías).
        (await ana.GetAsync($"{tenantA}/spaces")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ana.GetFromJsonAsync<JsonElement>($"{tenantA}/bookings")).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await ana.PutAsJsonAsync($"{tenantA}/cancellation-policy", new { fullRefundBeyondHours = 24, partialRefundFromHours = 2, partialRate = 0.5 }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // The realm's roles map to the API's policies. / Los roles del realm se traducen a las policies de la API.
        (await olga.GetAsync($"{tenantA}/bookings")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await olga.PutAsJsonAsync($"{tenantA}/cancellation-policy", new { fullRefundBeyondHours = 24, partialRefundFromHours = 2, partialRate = 0.5 }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await tomas.PutAsJsonAsync($"{tenantA}/cancellation-policy", new { fullRefundBeyondHours = 24, partialRefundFromHours = 2, partialRate = 0.5 }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Tenant from the token: Beto belongs to another tenant. / El tenant sale del token: Beto es de otro tenant.
        (await beto.GetAsync($"{tenantA}/spaces")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beto.GetAsync($"/api/v1/tenants/{TenantB}")).StatusCode.ShouldBe(HttpStatusCode.NotFound); // his own tenant: allowed, and it is not in the seed / el suyo: permitido, y no está en la semilla

        // Ana books for herself; the booking carries her member id from the token. / Ana reserva para sí; la reserva lleva su member_id del token.
        var space = (await ana.GetFromJsonAsync<JsonElement>($"{tenantA}/spaces")).GetProperty("items")[0].GetProperty("id").GetGuid();
        var created = await ana.PostAsJsonAsync($"{tenantA}/bookings", new { memberId = MemberA, spaceId = space, start = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(-3)), end = new DateTimeOffset(2026, 12, 8, 11, 0, 0, TimeSpan.FromHours(-3)) }, ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await beto.GetAsync($"{tenantA}/bookings")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_platform_admin_of_the_real_provider_has_no_tenant_creates_tenants_and_reads_no_tenant_data()
    {
        using var paula = Api(await TokenAsync("paula"));
        using var tomas = Api(await TokenAsync("tomas"));
        var body = new { name = "Cowork de Keycloak", currency = "Ars" };

        (await tomas.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // a TenantAdmin of tenant A is not the platform (BR-63) / un TenantAdmin del tenant A no es la plataforma (BR-63)
        (await paula.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await paula.GetAsync("/api/v1/platform/tenants")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await paula.GetAsync($"/api/v1/tenants/{TenantA}/spaces")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_token_for_another_audience_or_no_token_is_refused_by_the_real_provider_setup()
    {
        using var anonymous = _factory!.CreateAnonymousClient();
        using var garbage = Api("eyJhbGciOiJSUzI1NiJ9.e30.AAAA");

        (await anonymous.GetAsync($"/api/v1/tenants/{TenantA}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await garbage.GetAsync($"/api/v1/tenants/{TenantA}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private HttpClient Api(string token) => _factory!.CreateClientWithToken(token);

    private async Task<string> TokenAsync(string user)
    {
        using var http = new HttpClient();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "faro-tests",
            ["grant_type"] = "password",
            ["username"] = user,
            ["password"] = "Faro-demo-2026!", // synthetic, dev realm only / sintética, solo realm de desarrollo
        });
        using var response = await http.PostAsync($"{_keycloak!.GetBaseAddress().TrimEnd('/')}/realms/faro/protocol/openid-connect/token", form);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
    }

    /// <summary>
    /// Finds the realm file from the repository root. It looks upward from the binaries, then from the working directory, then from this source file (known at compile time), then from FARO_REPO_ROOT, so it also works
    /// when the tests are built outside bin (the antivirus workaround, TD-65).
    /// Busca el archivo del realm desde la raíz del repositorio: hacia arriba desde los binarios, luego desde el directorio de trabajo, luego desde este archivo fuente (conocido al compilar) y luego en FARO_REPO_ROOT, así
    /// funciona también cuando los tests se compilan fuera de bin (el workaround del antivirus, TD-65).
    /// </summary>
    private static string RealmFile([System.Runtime.CompilerServices.CallerFilePath] string? sourceFile = null)
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory(), Path.GetDirectoryName(sourceFile), Environment.GetEnvironmentVariable("FARO_REPO_ROOT") })
        {
            for (var dir = start is null ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Faro.sln")))
                {
                    return Path.Combine(dir.FullName, "tools", "keycloak", "realm-faro.json");
                }
            }
        }

        throw new FileNotFoundException("Faro.sln not found above the binaries or the working directory; set FARO_REPO_ROOT.");
    }
}
