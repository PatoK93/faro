using Faro.Api.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Health for the orchestrator (UC-82). Liveness says "the process answers" and looks at nothing else: if it looked at the database, a database outage would make
/// Kubernetes restart every healthy pod, which fixes nothing. Readiness says "I can serve now": the database answers. Redis is not checked because the cache fails open.
/// Salud para el orquestador (UC-82). Liveness dice «el proceso responde» y no mira nada más: si mirara la base, una caída de la base haría que Kubernetes reinicie todos
/// los pods sanos, sin arreglar nada. Readiness dice «puedo atender ahora»: la base responde. Redis no se chequea porque la caché falla abierta.
/// </summary>
internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddFaroHealth(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<DatabaseReadyCheck>("database", tags: [ReadyTag]);
        return services;
    }

    public static void MapFaroHealth(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) }).AllowAnonymous();
    }
}

internal sealed class DatabaseReadyCheck(FaroDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("database unreachable");
}
