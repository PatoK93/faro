using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Faro.E2E.Pages;
using Microsoft.Playwright;

namespace Faro.E2E;

/// <summary>UC-159 and UC-164: API tests with Playwright's own request client and automatic accessibility checks with axe. / Pruebas de API con el cliente de Playwright y accesibilidad con axe.</summary>
public sealed class ApiAndAccessibilityTests(E2EEnvironment env) : FaroTest(env)
{
    private static async Task<string> TokenAsync(string user)
    {
        using var http = new HttpClient();
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "faro-tests",
            ["grant_type"] = "password",
            ["username"] = user,
            ["password"] = E2EEnvironment.DemoPassword,
        });
        using var res = await http.PostAsync(new Uri(E2EEnvironment.Keycloak, "/realms/faro/protocol/openid-connect/token"), form);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
    }

    [Fact]
    public async Task Catalog_without_a_token_is_401_and_with_a_token_is_200()
    {
        var token = await TokenAsync("ana");
        var tenant = JsonDocument.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Pad(token.Split('.')[1])))).RootElement.GetProperty("tenant_id").GetString();
        var api = Page.Context.APIRequest;

        var anonymous = await api.GetAsync($"{E2EEnvironment.Api}api/v1/tenants/{tenant}/spaces");
        anonymous.Status.ShouldBe((int)HttpStatusCode.Unauthorized);

        var authorised = await api.GetAsync($"{E2EEnvironment.Api}api/v1/tenants/{tenant}/spaces", new APIRequestContextOptions { Headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" } });
        authorised.Status.ShouldBe((int)HttpStatusCode.OK);
        (await authorised.JsonAsync())!.Value.GetProperty("total").GetInt32().ShouldBe(4);
    }

    [Theory]
    [InlineData("/espacios")]
    [InlineData("/disponibilidad")]
    [InlineData("/mis-reservas")]
    public async Task Screen_has_no_wcag_violations(string path)
    {
        await new LoginPage(Page).SignInAsync("ana", path);
        await Page.GetByRole(AriaRole.Heading, new() { Level = 1 }).WaitForAsync();
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var results = await Page.RunAxe(new AxeRunOptions { RunOnly = new RunOnlyOptions { Type = "tag", Values = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"] } });

        results.Violations.Select(v => v.Id).ShouldBeEmpty();
    }

    private static string Pad(string base64Url) => base64Url.Replace('-', '+').Replace('_', '/').PadRight(base64Url.Length + ((4 - (base64Url.Length % 4)) % 4), '=');
}
