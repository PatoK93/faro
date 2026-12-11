using Faro.Billing.Service;

// Explicit entry point (no top-level statements) so this assembly does not export a second global "Program" next to the API's, which tests reference together.
// Punto de entrada explícito (sin instrucciones de nivel superior) para que este ensamblado no exporte un segundo "Program" global junto al de la API, que los tests referencian a la vez.
internal static class BillingServiceProgram
{
    private static async Task Main(string[] args)
    {
        var app = BillingApp.Create(args);
        try
        {
            await BillingApp.PrepareDatabaseAsync(app.Services, CancellationToken.None).ConfigureAwait(false);
            await app.RunAsync().ConfigureAwait(false);
        }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }
}
