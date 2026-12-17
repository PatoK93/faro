using Microsoft.Playwright;

namespace Faro.E2E;

/// <summary>
/// Where the running system is and one shared browser (UC-159). The suite does not start Faro: it needs the front on 4200, the API on 5080 and Keycloak on 8180
/// (CI starts them through the Playwright TypeScript config; locally see docs/testing-strategy.md). Without <c>FARO_E2E_DOTNET=1</c> every test is skipped, so a plain
/// <c>dotnet test</c> of the solution never needs the stack.
/// Dónde está el sistema en marcha y un navegador compartido (UC-159). La suite no arranca Faro: necesita el front en 4200, la API en 5080 y Keycloak en 8180.
/// Sin <c>FARO_E2E_DOTNET=1</c> todas las pruebas se saltean, así un <c>dotnet test</c> de la solución no necesita el sistema.
/// </summary>
public sealed class E2EEnvironment : IAsyncLifetime
{
    public static readonly Uri Front = new(Environment.GetEnvironmentVariable("FARO_E2E_FRONT") ?? "http://localhost:4200");
    public static readonly Uri Api = new(Environment.GetEnvironmentVariable("FARO_E2E_API") ?? "http://localhost:5080");
    public static readonly Uri Keycloak = new(Environment.GetEnvironmentVariable("FARO_E2E_KEYCLOAK") ?? "http://localhost:8180");

    /// <summary>Synthetic dev-realm password (tools/keycloak/make-realm.mjs); same variable as the TypeScript suite. / Clave sintética del realm de desarrollo.</summary>
    public static readonly string DemoPassword = Environment.GetEnvironmentVariable("FARO_E2E_PASSWORD") ?? "Faro-demo-2026!";

    private IPlaywright? _playwright;

    public static bool Enabled => Environment.GetEnvironmentVariable("FARO_E2E_DOTNET") == "1";

    public IBrowser Browser { get; private set; } = null!;

    /// <summary>Where failing tests leave their Playwright trace (CI uploads it). / Donde las pruebas que fallan dejan su traza (CI la sube).</summary>
    public static string TraceDir => Environment.GetEnvironmentVariable("FARO_E2E_TRACES") ?? Path.Combine(AppContext.BaseDirectory, "traces");

    public async ValueTask InitializeAsync()
    {
        if (!Enabled)
        {
            return;
        }

        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    public async ValueTask DisposeAsync()
    {
        if (Browser is not null)
        {
            await Browser.DisposeAsync();
        }

        _playwright?.Dispose();
    }
}

[CollectionDefinition("e2e", DisableParallelization = true)]
#pragma warning disable CA1711 // xunit naming: this is the collection definition. / definición de colección de xunit.
public sealed class E2ESuite : ICollectionFixture<E2EEnvironment>;
