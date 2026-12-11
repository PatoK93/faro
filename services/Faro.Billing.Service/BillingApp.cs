using Faro.Billing.Contracts;
using Faro.Billing.Service.Data;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Faro.Billing.Service;

/// <summary>
/// The Billing service (ADR-007): its own process and database. It consumes billing.commands, charges through the (simulated) provider, answers on
/// bookings.replies through its own outbox and serves the invoice of a booking over HTTP.
/// El servicio de Facturación (ADR-007): proceso y base propios. Consume billing.commands, cobra con el proveedor (simulado), responde en bookings.replies
/// con su propio outbox y sirve la factura de una reserva por HTTP.
/// </summary>
internal static class BillingApp
{
    public static WebApplication Create(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

        // Read when a context is built, not now: the test framework adds its configuration after this method starts, and reading early gave every test host the same database.
        // Se lee al construir el contexto, no ahora: el framework de tests agrega su configuración después de que este método empieza, y leer antes daba a todos los hosts de test la misma base.
        builder.Services.AddDbContext<BillingDbContext>((sp, o) => o.UseSqlServer(ConnectionOf(sp), sql => sql.MigrationsAssembly(typeof(BillingDbContext).Assembly.FullName)));
        builder.Services.AddDbContext<ProviderDbContext>((sp, o) => o.UseSqlServer(ConnectionOf(sp)));
        builder.Services.AddScoped<IBillingDb>(sp => sp.GetRequiredService<BillingDbContext>());
        builder.Services.AddScoped<IMessagingDb>(sp => sp.GetRequiredService<BillingDbContext>());
        builder.Services.AddScoped<IPaymentProvider, SimulatedPaymentProvider>();
        builder.Services.AddOptions<BillingOptions>().BindConfiguration(BillingOptions.Section);
        builder.Services.AddOptions<ProviderOptions>().BindConfiguration(ProviderOptions.Section);
        builder.Services.AddOptions<DatabaseSettings>().BindConfiguration("Database");
        builder.Services.AddSingleton(TimeProvider.System);

        builder.Services.AddMessaging(builder.Configuration);
        builder.Services.AddMessageHandler<ChargeBookingRequested, ChargeBookingHandler>();
        builder.Services.AddMessageHandler<VoidInvoiceRequested, VoidInvoiceHandler>();
        builder.Services.AddQueueConsumer(Queues.BillingCommands, "billing");
        builder.Services.AddOutboxPublisher();
        builder.Services.AddProblemDetails();
        builder.Services.AddServiceKey(builder.Environment.IsDevelopment()); // callers must be another Faro service (UC-76) / quien llama debe ser otro servicio de Faro (UC-76)

        var app = builder.Build();
        app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "faro-billing" }));
        app.MapGet("/api/v1/tenants/{tenantId:guid}/invoices/by-booking/{bookingId:guid}", async (Guid tenantId, Guid bookingId, IBillingDb db, CancellationToken ct) =>
            await InvoiceQueries.FindByBookingAsync(db, tenantId, bookingId, ct).ConfigureAwait(false) is { } invoice ? Results.Ok(invoice) : Results.NotFound())
            .RequireServiceKey();
        app.MapDeadLetterAdmin(g => g.RequireServiceKey(), Queues.BillingCommands);
        return app;
    }

    private static string ConnectionOf(IServiceProvider sp) =>
        sp.GetRequiredService<IConfiguration>().GetConnectionString("Billing") ?? throw new InvalidOperationException("Set ConnectionStrings:Billing (dotnet user-secrets).");

    /// <summary>Applies migrations and creates the provider's table. Called before the host starts consuming. / Aplica migraciones y crea la tabla del proveedor. Se llama antes de que el host empiece a consumir.</summary>
    public static async Task PrepareDatabaseAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        using var scope = services.CreateScope();
        if (scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<DatabaseSettings>>().Value.MigrateOnStartup)
        {
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }

        await scope.ServiceProvider.GetRequiredService<ProviderDbContext>().EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class DatabaseSettings
{
    public bool MigrateOnStartup { get; set; } = true;
}
