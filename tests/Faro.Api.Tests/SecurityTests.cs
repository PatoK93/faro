using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// Step 10 (v0.10): authentication, roles, tenant from the token, ownership, rate limit per subject and headers. UC-71 to UC-75, BR-60 to BR-62, NFR-25, NFR-26.
/// Paso 10 (v0.10): autenticación, roles, tenant del token, propiedad, rate limit por sujeto y cabeceras. UC-71 a UC-75, BR-60 a BR-62, NFR-25, NFR-26.
/// </summary>
public sealed partial class SecurityTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _admin;

    public SecurityTests() => _admin = _factory.CreateClient();

    public void Dispose()
    {
        _admin.Dispose();
        _factory.Dispose();
    }

    // ---- UC-71: the token is validated in full / el token se valida entero ----

    [Fact]
    public async Task No_token_is_401_with_problem_details_and_a_bearer_challenge()
    {
        using var http = _factory.CreateAnonymousClient();

        var response = await http.GetAsync($"/api/v1/tenants/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldStartWith("Bearer");
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
    }

    public static TheoryData<string> BrokenTokens()
    {
        var t = Guid.NewGuid();
        using var other = RSA.Create(2048);
        var otherKey = new RsaSecurityKey(other) { KeyId = "faro-test" };
        return new TheoryData<string>
        {
            TestTokens.Issue(t, Roles.TenantAdmin, expires: DateTimeOffset.UtcNow.AddMinutes(-10)),           // expired / vencido
            TestTokens.Issue(t, Roles.TenantAdmin, audience: "another-api"),                                    // meant for another API / para otra API
            TestTokens.Issue(t, Roles.TenantAdmin, issuer: "https://evil.example/realms/faro"),                 // another issuer / otro emisor
            TestTokens.Issue(t, Roles.TenantAdmin, signWith: otherKey),                                         // signed with another key / firmado con otra clave
            Unsigned(t),                                                                                        // alg none
            HmacWithThePublicKey(t),                                                                            // algorithm confusion / confusión de algoritmo
            "not-a-jwt",
        };
    }

    [Theory]
    [MemberData(nameof(BrokenTokens))]
    public async Task A_token_that_fails_any_check_is_401(string token)
    {
        using var http = _factory.CreateClientWithToken(token);

        (await http.GetAsync($"/api/v1/tenants/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- UC-72, BR-60: roles ----

    [Fact]
    public async Task A_token_with_no_known_role_is_403()
    {
        var s = await _factory.SeedAsync(_admin);
        using var http = _factory.CreateClientWithToken(TestTokens.Issue(s.Tenant, "Visitor"));

        (await http.GetAsync(s.Url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Member_reads_the_catalog_but_cannot_change_it_or_act_as_staff()
    {
        var s = await _factory.SeedAsync(_admin);
        using var member = _factory.CreateMemberClient(s.Member);

        (await member.GetAsync($"{s.Url}/spaces")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await member.PostAsJsonAsync($"{s.Url}/spaces", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.PutAsJsonAsync($"{s.Url}/cancellation-policy", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.PostAsJsonAsync($"{s.Url}/members", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.PostAsync($"{s.Url}/bookings/{Guid.NewGuid()}/check-in", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.PostAsJsonAsync($"{s.Url}/members/{s.Member}/unblock", new { reason = "x" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Operator_does_staff_work_but_not_administration()
    {
        var s = await _factory.SeedAsync(_admin);
        using var op = _factory.CreateOperatorClient();

        (await op.PostAsJsonAsync($"{s.Url}/plans", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await op.PutAsJsonAsync($"{s.Url}/cancellation-policy", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await op.GetAsync($"{s.Url}/bookings")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await op.PostAsync($"{s.Url}/bookings/{Guid.NewGuid()}/check-in", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound); // allowed, and the booking does not exist / permitido, y la reserva no existe
    }

    [Fact]
    public async Task Only_a_platform_admin_creates_tenants_and_a_tenant_admin_of_any_tenant_cannot()
    {
        using var member = _factory.CreateMemberClient(Guid.NewGuid());
        using var op = _factory.CreateOperatorClient();
        using var tenantAdmin = _factory.CreateClientWithToken(TestTokens.Issue(Guid.NewGuid(), Roles.TenantAdmin));
        using var platform = _factory.CreateClientWithToken(TestTokens.IssuePlatform());
        var body = new { name = "Otro Cowork", currency = "Ars" };

        (await member.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await op.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await tenantAdmin.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // the old shortcut is closed (BR-63) / el atajo viejo está cerrado (BR-63)
        (await platform.PostAsJsonAsync("/api/v1/tenants", body, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Dead_letter_administration_needs_a_platform_admin()
    {
        using var member = _factory.CreateMemberClient(Guid.NewGuid());
        using var anonymous = _factory.CreateAnonymousClient();
        using var tenantAdmin = _factory.CreateClientWithToken(TestTokens.Issue(Guid.NewGuid(), Roles.TenantAdmin));
        using var platform = _factory.CreateClientWithToken(TestTokens.IssuePlatform());

        (await anonymous.GetAsync("/admin/dead-letters/bookings.replies")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await member.GetAsync("/admin/dead-letters/bookings.replies")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await tenantAdmin.GetAsync("/admin/dead-letters/bookings.replies")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await platform.GetAsync("/admin/dead-letters/bookings.replies")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- BR-63, UC-228, UC-229: platform operator / operador de plataforma ----

    [Fact]
    public async Task The_platform_list_shows_every_tenant_with_counts_only_and_to_the_platform_admin_only()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);
        using var platform = _factory.CreateClientWithToken(TestTokens.IssuePlatform("platform-sub-1"));
        using var tenantAdmin = _factory.CreateClientWithToken(TestTokens.Issue(a.Tenant, Roles.TenantAdmin));
        using var anonymous = _factory.CreateAnonymousClient();

        (await anonymous.GetAsync("/api/v1/platform/tenants")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await tenantAdmin.GetAsync("/api/v1/platform/tenants")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var response = await platform.GetAsync("/api/v1/platform/tenants?pageSize=100");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = json.GetProperty("items").EnumerateArray().ToList();
        items.Select(i => i.GetProperty("id").GetGuid()).ShouldContain(a.Tenant);
        items.Select(i => i.GetProperty("id").GetGuid()).ShouldContain(b.Tenant);
        var line = items.First(i => i.GetProperty("id").GetGuid() == a.Tenant);
        line.GetProperty("members").GetInt32().ShouldBeGreaterThan(0);
        line.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "name", "status", "currency", "locations", "spaces", "members"], ignoreOrder: true); // counts, never bookings or people / conteos, nunca reservas ni personas
        json.GetProperty("total").GetInt32().ShouldBeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task A_platform_admin_is_not_a_tenant_admin_and_reads_no_tenant_data()
    {
        var s = await _factory.SeedAsync(_admin);
        using var platform = _factory.CreateClientWithToken(TestTokens.IssuePlatform());

        foreach (var url in new[] { s.Url, $"{s.Url}/bookings", $"{s.Url}/spaces" })
        {
            (await platform.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, url);
        }

        (await platform.PostAsJsonAsync($"{s.Url}/plans", new { }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Every_platform_call_leaves_an_audit_line_with_the_caller_and_never_the_token()
    {
        using var platform = _factory.CreateClientWithToken(TestTokens.IssuePlatform("platform-sub-audit"));
        var token = TestTokens.IssuePlatform("platform-sub-audit");

        (await platform.GetAsync("/api/v1/platform/tenants")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await platform.PostAsJsonAsync("/api/v1/tenants", new { name = "Auditado", currency = "Ars" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await platform.GetAsync("/admin/dead-letters/bookings.replies")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var lines = _factory.PlatformLog.Lines;
        lines.ShouldContain(l => l.Contains("GET /api/v1/platform/tenants by platform-sub-audit", StringComparison.Ordinal));
        lines.ShouldContain(l => l.Contains("POST /api/v1/tenants by platform-sub-audit", StringComparison.Ordinal));
        lines.ShouldContain(l => l.Contains("GET /admin/dead-letters/bookings.replies by platform-sub-audit", StringComparison.Ordinal));
        var tokenStart = token.Substring(0, 30);
        lines.ShouldNotContain(l => l.Contains(tokenStart, StringComparison.Ordinal));
    }

    // ---- UC-73, NFR-25, NFR-26: every endpoint, one by one / cada endpoint, uno por uno ----

    [Fact]
    public async Task Every_endpoint_outside_the_public_list_refuses_anonymous_callers()
    {
        using var http = _factory.CreateAnonymousClient();
        var tenant = Guid.NewGuid();

        var refused = new List<string>();
        var endpoints = Endpoints(tenant).ToList();
        endpoints.Count.ShouldBeGreaterThan(30, "the walk must really find the API's endpoints / el recorrido debe encontrar de verdad los endpoints de la API");
        foreach (var (method, url) in endpoints.Where(e => !IsPublic(e.Url)))
        {
            using var request = Request(method, url);
            using var response = await http.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                refused.Add($"{method} {url} -> {(int)response.StatusCode}");
            }
        }

        refused.ShouldBeEmpty("every endpoint must answer 401 with no token / todo endpoint debe responder 401 sin token");
    }

    [Fact]
    public async Task A_token_of_tenant_A_is_refused_on_every_route_of_tenant_B()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);
        var tokens = new[]
        {
            TestTokens.Issue(a.Tenant, Roles.TenantAdmin),
            TestTokens.Issue(a.Tenant, Roles.Operator),
            TestTokens.Issue(a.Tenant, Roles.Member, a.Member),
        };

        var leaks = new List<string>();
        foreach (var token in tokens)
        {
            using var http = _factory.CreateClientWithToken(token);
            foreach (var (method, url) in Endpoints(b.Tenant).Where(e => e.Url.Contains(b.Tenant.ToString(), StringComparison.Ordinal)))
            {
                using var request = Request(method, url);
            using var response = await http.SendAsync(request);
                if (response.StatusCode != HttpStatusCode.Forbidden)
                {
                    leaks.Add($"{method} {url} -> {(int)response.StatusCode}");
                }
            }
        }

        leaks.ShouldBeEmpty("a token of another tenant must get 403 on every route that names a tenant / un token de otro tenant debe recibir 403 en toda ruta que nombre un tenant");
    }

    [Fact]
    public async Task Tenant_A_cannot_read_list_or_change_tenant_B_data_and_B_is_left_untouched()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);
        using var adminA = _factory.CreateClientWithToken(TestTokens.Issue(a.Tenant, Roles.TenantAdmin));
        using var memberB = _factory.CreateMemberClient(b.Member);
        var created = await memberB.PostAsJsonAsync($"{b.Url}/bookings", ApiFactory.Booking(b, b.Room, b.Member, 10), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var bookingB = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // read by id, list, write: all refused / lectura por id, listado, escritura: todo rechazado
        (await adminA.GetAsync($"{b.Url}/bookings/{bookingB}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.GetAsync($"{b.Url}/bookings")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.GetAsync($"{b.Url}/spaces")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.PostAsync($"{b.Url}/bookings/{bookingB}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.PostAsJsonAsync($"{b.Url}/bookings/{bookingB}/cancel", new { reason = "x", operatorReason = "Maintenance" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.GetAsync($"{b.Url}/bookings/{bookingB}/invoice")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await adminA.PostAsJsonAsync($"{b.Url}/spaces", new { locationId = Guid.NewGuid(), name = "Intruso", type = "FlexDesk", capacity = 1, hourlyRate = 1 }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // a booking id of B under A's own tenant is not found: the filter by tenant (UC-31) still holds under identity
        // un id de reserva de B bajo el tenant de A no existe: el filtro por tenant (UC-31) sigue valiendo con identidad
        (await adminA.GetAsync($"{a.Url}/bookings/{bookingB}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await adminA.PostAsync($"{a.Url}/bookings/{bookingB}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // B's booking is exactly as it was / la reserva de B está igual que antes
        var still = await _admin.GetFromJsonAsync<JsonElement>($"{b.Url}/bookings/{bookingB}");
        still.GetProperty("status").GetString().ShouldBe("Pending");
        (await _admin.GetFromJsonAsync<JsonElement>($"{b.Url}/spaces")).GetProperty("items").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task The_tenant_comes_from_the_token_not_from_a_header_or_the_body()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);
        using var memberA = _factory.CreateClientWithToken(TestTokens.Issue(a.Tenant, Roles.Member, a.Member));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{b.Url}/bookings");
        request.Headers.Add("X-Tenant-Id", a.Tenant.ToString());

        (await memberA.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // booking for B's member while being A's: refused before the body is looked at / reservar con un miembro de B siendo de A: rechazado antes de mirar el cuerpo
        var created = await memberA.PostAsJsonAsync($"{a.Url}/bookings", ApiFactory.Booking(a, a.Room, b.Member, 10), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---- UC-74, BR-60, BR-62: a member only touches their own bookings / un member solo toca las suyas ----

    [Fact]
    public async Task A_member_sees_and_changes_only_their_own_bookings()
    {
        var s = await _factory.SeedAsync(_admin);
        using var ana = _factory.CreateMemberClient(s.Member);
        using var beto = _factory.CreateMemberClient(s.Member2);
        var created = await ana.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // Beto: not found, as if it did not exist / Beto: no existe, como si no estuviera
        (await beto.GetAsync($"{s.Url}/bookings/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await beto.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await beto.PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "x" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await beto.GetAsync($"{s.Url}/bookings/{id}/refund-preview")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await beto.GetAsync($"{s.Url}/bookings/{id}/invoice")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // listing: only theirs, and asking for another member is refused / listado: solo las suyas, y pedir las de otro se rechaza
        (await beto.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings")).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await beto.GetAsync($"{s.Url}/bookings?memberId={s.Member}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ana.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings")).GetProperty("items").GetArrayLength().ShouldBe(1);

        // booking in somebody else's name / reservar a nombre de otro
        (await beto.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 12), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // staff does see it / el personal sí la ve
        using var op = _factory.CreateOperatorClient();
        (await op.GetAsync($"{s.Url}/bookings/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await op.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings")).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task A_member_cannot_cancel_as_an_operator_even_if_they_say_so()
    {
        var s = await _factory.SeedAsync(_admin);
        using var ana = _factory.CreateMemberClient(s.Member);
        var created = await ana.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await ApiFactory.ConfirmAsync(ana, s.Url, id);
        _factory.Clock.Advance(TimeSpan.FromHours(22)); // 3 h before the start: a member gets a partial refund, an operator everything (BR-33) / 3 h antes del inicio: un member recibe reembolso parcial, un operador todo (BR-33)

        // initiator in the body is gone from the contract; operatorReason from a Member is ignored / initiator ya no existe en el contrato; el operatorReason de un Member se ignora
        var response = await ana.PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Quiero todo", initiator = "Operator", operatorReason = "Maintenance" }, ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rule = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refund").GetProperty("rule").GetString();
        rule.ShouldNotBe("BR-33");
    }

    [Fact]
    public async Task Staff_cancellation_needs_an_operator_reason()
    {
        var s = await _factory.SeedAsync(_admin);
        using var ana = _factory.CreateMemberClient(s.Member);
        var created = await ana.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var op = _factory.CreateOperatorClient();

        (await op.PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Obra" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await op.PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Obra", operatorReason = "Maintenance" }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- UC-75: rate limit per subject, lower for anonymous / por sujeto, menor para anónimos ----

    [Fact]
    public async Task Rate_limit_counts_each_signed_in_client_apart_and_anonymous_callers_by_ip()
    {
        using var limited = new ApiFactory().With("RateLimiting:PermitLimit", "2").With("RateLimiting:AnonymousPermitLimit", "1");
        var tenant = Guid.NewGuid();
        using var one = limited.CreateClientWithToken(TestTokens.Issue(tenant, Roles.TenantAdmin, subject: "client-one"));
        using var two = limited.CreateClientWithToken(TestTokens.Issue(tenant, Roles.TenantAdmin, subject: "client-two"));
        using var nobody = limited.CreateAnonymousClient();
        var url = $"/api/v1/tenants/{tenant}";

        (await one.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await one.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await one.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await two.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.NotFound); // its own budget / su propio presupuesto

        (await nobody.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var again = await nobody.GetAsync(url);
        again.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests); // guessing without a token runs out fast / adivinar sin token se agota rápido
        again.Headers.Contains("Retry-After").ShouldBeTrue();
    }

    // ---- API8: hardening headers / cabeceras de endurecimiento ----

    [Fact]
    public async Task Api_responses_carry_hardening_headers_and_are_not_cacheable()
    {
        var s = await _factory.SeedAsync(_admin);

        using var response = await _admin.GetAsync($"{s.Url}/spaces");

        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        response.Headers.GetValues("Referrer-Policy").ShouldContain("no-referrer");
        response.Headers.GetValues("X-Frame-Options").ShouldContain("DENY");
        response.Headers.GetValues("Cross-Origin-Resource-Policy").ShouldContain("same-origin");
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("frame-ancestors 'none'");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
        response.Headers.Contains("Server").ShouldBeFalse();
    }

    [Fact]
    public async Task Public_openapi_document_also_carries_the_cross_origin_resource_policy()
    {
        using var response = await _factory.CreateClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("Cross-Origin-Resource-Policy").ShouldContain("same-origin");
    }

    // ---- UC-76: credential between services / credencial entre servicios ----

    [Fact]
    public async Task Billing_service_refuses_callers_without_the_service_key()
    {
        using var billing = _factory.Billing.CreateClient();
        var url = $"/api/v1/tenants/{Guid.NewGuid()}/invoices/by-booking/{Guid.NewGuid()}";

        (await billing.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await billing.GetAsync("/admin/dead-letters/billing.commands")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var wrong = new HttpRequestMessage(HttpMethod.Get, url);
        wrong.Headers.Add("X-Faro-Service-Key", "not-the-key");
        (await billing.SendAsync(wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var right = new HttpRequestMessage(HttpMethod.Get, url);
        right.Headers.Add("X-Faro-Service-Key", ApiFactory.ServiceKeyForTests);
        (await billing.SendAsync(right)).StatusCode.ShouldBe(HttpStatusCode.NotFound); // authenticated; there is just no such invoice / autenticado; solo que esa factura no existe
    }

    // ---- helpers ----

    private IEnumerable<(HttpMethod Method, string Url)> Endpoints(Guid tenant)
    {
        var dataSource = _factory.Services.GetRequiredService<EndpointDataSource>();
        foreach (var endpoint in dataSource.Endpoints.OfType<RouteEndpoint>())
        {
            var raw = endpoint.RoutePattern.RawText ?? string.Empty;
            var url = Placeholder().Replace(raw, m => m.Groups[1].Value switch
            {
                "version" => "1",
                "tenantId" => tenant.ToString(),
                "queue" => "bookings.replies",
                "documentName" => "v1",
                _ => Guid.NewGuid().ToString(),
            });
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
            foreach (var method in methods)
            {
                yield return (new HttpMethod(method), url);
            }
        }
    }

    private static bool IsPublic(string url) =>
        url == "/" || url == "/version" || url.StartsWith("/health/", StringComparison.Ordinal) || url.StartsWith("/openapi", StringComparison.Ordinal) || url.StartsWith("/scalar", StringComparison.Ordinal);

    private static HttpRequestMessage Request(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        if (method != HttpMethod.Get && method != HttpMethod.Delete)
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static string Unsigned(Guid tenant)
    {
        static string B64(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));
        var payload = $$"""{"iss":"{{TestTokens.Issuer}}","aud":"{{TestTokens.Audience}}","sub":"x","roles":"TenantAdmin","tenant_id":"{{tenant}}","exp":{{DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()}}}""";
        return B64("""{"alg":"none","typ":"JWT"}""") + "." + B64(payload) + ".";
    }

    private static string HmacWithThePublicKey(Guid tenant)
    {
        // The classic attack: sign with HS256 using the public key as the secret, hoping the API treats the key as a shared secret. / El ataque clásico: firmar con HS256 usando la clave pública como secreto, esperando que la API la trate como secreto compartido.
        var secret = ((RsaSecurityKey)TestTokens.PublicKey).Rsa?.ExportRSAPublicKey() ?? ((RsaSecurityKey)TestTokens.PublicKey).Parameters.Modulus!;
        var key = new SymmetricSecurityKey(SHA256.HashData(secret)) { KeyId = "faro-test" };
        var jwt = new JwtSecurityToken(TestTokens.Issuer, TestTokens.Audience, [new("sub", "x"), new("roles", "TenantAdmin"), new("tenant_id", tenant.ToString())], DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    [GeneratedRegex(@"\{([^}:]+)(?::[^}]*)?\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();
}
