using System.Text.Json;
using Faro.Api.Contracts;
using StackExchange.Redis;

namespace Faro.Api.Services;

/// <summary>
/// Cache-aside for free slots (UC-32). The cache may be stale up to 30 s (<c>RedisAvailabilityCache.Ttl</c>) and is never read to confirm
/// or create a booking (NFR-02): those always go to the database.
/// Cache-aside de las franjas libres (UC-32). Puede estar desactualizada hasta 30 s (<c>RedisAvailabilityCache.Ttl</c>) y nunca se lee para
/// confirmar ni crear una reserva (NFR-02): eso siempre va a la base.
/// </summary>
internal interface IAvailabilityCache
{
    Task<SpaceAvailabilityResponse?> GetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, CancellationToken ct);

    Task SetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, SpaceAvailabilityResponse value, CancellationToken ct);

    /// <summary>Drops every cached day of a space (a booking was created, confirmed, cancelled or expired). / Descarta todos los días cacheados de un espacio.</summary>
    Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct);
}

/// <summary>No cache: every read goes to the database. Used when Redis is not configured. / Sin caché: toda lectura va a la base. Se usa si Redis no está configurado.</summary>
internal sealed class NoAvailabilityCache : IAvailabilityCache
{
    public Task<SpaceAvailabilityResponse?> GetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, CancellationToken ct) =>
        Task.FromResult<SpaceAvailabilityResponse?>(null);

    public Task SetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, SpaceAvailabilityResponse value, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Redis implementation. Invalidation bumps a per-space version counter instead of deleting keys one by one:
/// old entries become unreachable and expire by TTL. Redis down means a cache miss, never an error (fail open).
/// Implementación con Redis. Invalidar sube un contador de versión por espacio en vez de borrar claves una a una:
/// las entradas viejas quedan inalcanzables y vencen por TTL. Redis caído es un miss, nunca un error (falla abierto).
/// </summary>
internal sealed partial class RedisAvailabilityCache(IConnectionMultiplexer redis, ILogger<RedisAvailabilityCache> logger) : IAvailabilityCache, IDisposable
{
    public void Dispose() => redis.Dispose();

    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<SpaceAvailabilityResponse?> GetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, CancellationToken ct)
    {
        try
        {
            var db = redis.GetDatabase();
            var key = await KeyAsync(db, tenantId, spaceId, date, durationMinutes).ConfigureAwait(false);
            var hit = await db.StringGetAsync(key).ConfigureAwait(false);
            return hit.HasValue ? JsonSerializer.Deserialize<SpaceAvailabilityResponse>((string)hit!, Json) : null;
        }
#pragma warning disable CA1031 // Cache failure must never fail the request. / Un fallo de la caché nunca debe romper el pedido.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "get", ex);
            return null;
        }
    }

    public async Task SetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, SpaceAvailabilityResponse value, CancellationToken ct)
    {
        try
        {
            var db = redis.GetDatabase();
            var key = await KeyAsync(db, tenantId, spaceId, date, durationMinutes).ConfigureAwait(false);
            await db.StringSetAsync(key, JsonSerializer.Serialize(value, Json), Ttl).ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "set", ex);
        }
    }

    public async Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
    {
        try
        {
            await redis.GetDatabase().StringIncrementAsync(VersionKey(tenantId, spaceId)).ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "invalidate", ex);
        }
    }

    // The tenant id is part of every key, so a tenant can never read another tenant's entries (UC-31).
    // El id del tenant es parte de toda clave: un tenant nunca puede leer entradas de otro (UC-31).
    private static string VersionKey(Guid tenantId, Guid spaceId) => $"faro:avail:ver:{tenantId:N}:{spaceId:N}";

    private static async Task<string> KeyAsync(IDatabase db, Guid tenantId, Guid spaceId, DateOnly date, int duration)
    {
        var version = (long?)await db.StringGetAsync(VersionKey(tenantId, spaceId)).ConfigureAwait(false) ?? 0;
        return $"faro:avail:{tenantId:N}:{spaceId:N}:v{version}:{date:yyyy-MM-dd}:{duration}";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Availability cache {Operation} failed; going to the database")]
    private static partial void LogFailure(ILogger logger, string operation, Exception ex);
}
