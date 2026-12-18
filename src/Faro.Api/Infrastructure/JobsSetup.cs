using System.ComponentModel.DataAnnotations;
using Faro.Api.Security;
using Faro.Api.Services;
using Hangfire;
using Hangfire.Dashboard;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Background jobs (step 25, ADR-024), from the "Jobs" section. Hangfire keeps its state in the Faro database, schema "hangfire".
/// Trabajos en segundo plano (paso 25, ADR-024), de la sección "Jobs". Hangfire guarda su estado en la base de Faro, esquema "hangfire".
/// </summary>
internal sealed class JobsOptions
{
    public const string Section = "Jobs";

    /// <summary>False in tests that call the job directly. / False en los tests que llaman al trabajo directo.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Cron of the overdue sweep (UTC). Hangfire's smallest step is one minute, enough for a 15-minute expiry (BR-09). / Cron del barrido (UTC). El paso mínimo de Hangfire es un minuto, suficiente para un vencimiento de 15 minutos.</summary>
    [Required]
    public string SweepCron { get; set; } = Cron.Minutely();

    /// <summary>Maps /hangfire (platform admins only). Off by default: the browser cannot send a bearer token. / Mapea /hangfire (solo administradores de plataforma). Apagado por defecto: el navegador no manda un bearer token.</summary>
    public bool Dashboard { get; set; }

    /// <summary>Cron of the monthly plan fee (UTC): day 1, 00:00 (BR-58). / Cron de la cuota mensual del plan (UTC): día 1, 00:00 (BR-58).</summary>
    [Required]
    public string MonthlyFeeCron { get; set; } = Cron.Monthly();
}

internal static class JobsSetup
{
    public static IServiceCollection AddFaroJobs(this IServiceCollection services)
    {
        services.AddOptions<JobsOptions>().BindConfiguration(JobsOptions.Section).ValidateDataAnnotations().ValidateOnStart();
        services.AddScoped<OverdueSweepJob>();
        services.AddScoped<MonthlyFeeJob>();
        // Settings are read when Hangfire first needs them, not here, so environment and test overrides apply (same rule as Redis:Enabled). / Se leen cuando Hangfire los necesita, no acá, así valen los overrides de entorno y de tests (misma regla que Redis:Enabled).
        services.AddHangfire((sp, c) => c
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseFilter(new JobFailureMetricFilter())
            .UseSqlServerStorage(sp.GetRequiredService<IConfiguration>().GetConnectionString("Faro"), new Hangfire.SqlServer.SqlServerStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = true }));
        services.AddHangfireServer(o => o.WorkerCount = 2);
        return services;
    }

    public static WebApplication UseFaroJobs(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<JobsOptions>>().Value;
        if (!options.Enabled)
        {
            return app;
        }

        app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<OverdueSweepJob>(OverdueSweepJob.RecurringId, j => j.RunAsync(CancellationToken.None), options.SweepCron);
        app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<MonthlyFeeJob>(MonthlyFeeJob.RecurringId, j => j.RunAsync(CancellationToken.None), options.MonthlyFeeCron);
        if (options.Dashboard)
        {
            // Empty filter list: the endpoint's own policy decides, so only platform admins get in. / Lista de filtros vacía: decide la política del endpoint, así solo entran administradores de plataforma.
            app.MapHangfireDashboard("/hangfire", new DashboardOptions { Authorization = [] }).RequireAuthorization(FaroPolicies.Platform);
        }

        return app;
    }
}
