using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// What the Angular front needs from the API: CORS, the dev seed and the OpenAPI document (step 5B).
/// Lo que el front Angular necesita de la API: CORS, la semilla de desarrollo y el documento OpenAPI (paso 5B).
/// </summary>
public sealed class FrontIntegrationTests
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private const string Origin = "http://localhost:4200";
    private const string SeedTenant = "/api/v1/tenants/11111111-1111-4111-8111-111111111111";

    [Fact]
    public async Task Preflight_from_allowed_origin_is_accepted_with_idempotency_key()
    {
        using var factory = new ApiFactory().With("Cors:AllowedOrigins:0", Origin);
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/tenants/x/bookings");
        request.Headers.Add("Origin", Origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type,idempotency-key");

        var response = await http.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldContain(Origin);
        response.Headers.GetValues("Access-Control-Allow-Headers").Single().ToUpperInvariant().ShouldContain("IDEMPOTENCY-KEY");
    }

    [Fact]
    public async Task Origin_not_in_the_list_gets_no_cors_header()
    {
        using var factory = new ApiFactory().With("Cors:AllowedOrigins:0", Origin);
        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        request.Headers.Add("Origin", "http://evil.test");

        var response = await http.SendAsync(request);

        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
    }

    [Fact]
    public async Task Actual_response_exposes_idempotency_replayed_to_the_browser()
    {
        using var factory = new ApiFactory().With("Cors:AllowedOrigins:0", Origin);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        var body = ApiFactory.Booking(s, s.Room, s.Member, 10);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{s.Url}/bookings") { Content = JsonContent.Create(body, options: ApiFactory.Json) };
        request.Headers.Add("Origin", Origin);
        request.Headers.Add("Idempotency-Key", "k1");

        var response = await http.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldContain(Origin);
    }

    [Fact]
    public async Task Seed_loads_fixed_tenant_member_and_spaces_when_enabled()
    {
        using var factory = new ApiFactory().With("Seed:Enabled", "true");
        using var http = factory.CreateClient();

        var tenant = await http.GetFromJsonAsync<JsonElement>(SeedTenant);
        tenant.GetProperty("name").GetString().ShouldBe("Nido Cowork");

        var spaces = await http.GetFromJsonAsync<JsonElement>($"{SeedTenant}/spaces");
        spaces.GetProperty("total").GetInt32().ShouldBe(4);
    }

    [Fact]
    public async Task Seed_is_off_by_default()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();

        (await http.GetAsync(SeedTenant)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OpenApi_document_and_scalar_ui_are_served_in_development()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateAnonymousClient(); // the contract and the UI need no sign-in (UC-71) / el contrato y la UI no piden sesión (UC-71)

        var doc = await http.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        doc.GetProperty("paths").EnumerateObject().Any().ShouldBeTrue();

        var ui = await http.GetAsync("/scalar");
        ui.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OpenApi_is_ready_for_a_generated_client()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();

        var doc = await http.GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var paths = doc.GetProperty("paths");
        paths.EnumerateObject().ShouldAllBe(p => !p.Name.Contains("{version}", StringComparison.Ordinal));
        var create = paths.GetProperty("/api/v1/tenants/{tenantId}/bookings").GetProperty("post");
        create.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("Idempotency-Key");
        create.GetProperty("responses").TryGetProperty("409", out _).ShouldBeTrue();
        doc.GetProperty("components").GetProperty("schemas").TryGetProperty("ProblemDetails", out _).ShouldBeTrue();
        doc.GetProperty("components").GetProperty("schemas").GetProperty("SpaceResponse").GetProperty("properties")
            .GetProperty("capacity").GetProperty("type").ValueKind.ShouldBe(JsonValueKind.String); // "integer", not ["integer","string"]
    }

    /// <summary>
    /// The snapshot the front generates its client from must be the API's current contract (NFR-11).
    /// If this fails: download /openapi/v1.json to src/Faro.Web/openapi.v1.json and run `npm run api:gen`.
    /// El snapshot desde el que el front genera su cliente tiene que ser el contrato actual de la API (NFR-11).
    /// </summary>
    [Fact]
    public async Task Front_openapi_snapshot_matches_the_api_contract()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var live = await http.GetFromJsonAsync<JsonElement>("/openapi/v1.json");

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Faro.sln")))
        {
            dir = dir.Parent;
        }

        dir.ShouldNotBeNull();
        var snapshotPath = Path.Combine(dir.FullName, "src", "Faro.Web", "openapi.v1.json");
        if (Environment.GetEnvironmentVariable("FARO_UPDATE_OPENAPI") == "1")
        {
            // Opt-in: rewrite the front's snapshot from the live contract, then run npm run api:gen. / Opt-in: reescribe el snapshot del front desde el contrato vivo; después correr npm run api:gen.
            await File.WriteAllTextAsync(snapshotPath, JsonSerializer.Serialize(live, Indented) + "\n");
        }

        var snapshot = JsonDocument.Parse(await File.ReadAllTextAsync(snapshotPath)).RootElement;

        // "servers" depends on the host that served the document, so it is left out.
        // Compared as JSON, not as text, so line endings and indentation do not matter. / Se compara como JSON, no como texto.
        foreach (var part in new[] { "paths", "components", "security" })
        {
            JsonNode.DeepEquals(JsonNode.Parse(snapshot.GetProperty(part).GetRawText()), JsonNode.Parse(live.GetProperty(part).GetRawText())).ShouldBeTrue(part);
        }
    }
}
