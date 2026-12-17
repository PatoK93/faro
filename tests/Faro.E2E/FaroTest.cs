using Microsoft.Playwright;

namespace Faro.E2E;

/// <summary>
/// Base of every browser test: a fresh context per test, a trace that is kept only when the test fails (so CI shows what happened, like retain-on-failure in the
/// TypeScript suite) and a login helper. Tests share the API state, so they run one at a time and use slots no other test uses.
/// Base de toda prueba de navegador: un contexto nuevo por prueba, una traza que se guarda solo si la prueba falla y un helper de login.
/// </summary>
#pragma warning disable CA2213, CA1816 // the context is disposed in DisposeAsync (xunit v3 async lifetime). / el contexto se libera en DisposeAsync.
[Collection("e2e")]
public abstract class FaroTest(E2EEnvironment env) : IAsyncLifetime
{
    private IBrowserContext _context = null!;

    protected IPage Page { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(E2EEnvironment.Enabled, "Set FARO_E2E_DOTNET=1 with the system running (docs/testing-strategy.md).");
        _context = await env.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = E2EEnvironment.Front.ToString(), Locale = "es-AR" });
        await _context.Tracing.StartAsync(new TracingStartOptions { Screenshots = true, Snapshots = true, Sources = false });
        Page = await _context.NewPageAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_context is null)
        {
            return;
        }

        var failed = TestContext.Current.TestState?.Result == TestResult.Failed;
        var trace = failed ? Path.Combine(E2EEnvironment.TraceDir, $"{TestContext.Current.Test?.TestDisplayName.Replace(' ', '_')}.zip") : null;
        if (trace is not null)
        {
            Directory.CreateDirectory(E2EEnvironment.TraceDir);
        }

        await _context.Tracing.StopAsync(trace is null ? new TracingStopOptions() : new TracingStopOptions { Path = trace });
        await _context.CloseAsync();
        await _context.DisposeAsync();
    }
}
