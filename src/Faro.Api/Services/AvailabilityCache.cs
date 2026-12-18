using System.Text.Json;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
using StackExchange.Redis;

namespace Faro.Api.Services;

/// <summary>No cache: every read goes to the database. Used when Redis is not configured. / Sin caché: toda lectura va a la base. Se usa si Redis no está configurado.</summary>
internal sealed class NoAvailabilityCache : IAvailabilityCache
{
    public Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct) =>
        Task.FromResult<SpaceAvailability?>(null);

    public Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct) =>
        Task.CompletedTask;

    public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Redis implementation, behind a Polly pipeline (step 25, UC-202): a timeout per call and a circuit breaker, so while Redis is down the cache is skipped at once instead of waiting for a timeout on every request.
/// Implementación con Redis, detrás de un pipeline de Polly (paso 25, UC-202): timeout por llamada y circuit breaker, así con Redis caído la caché se saltea de una vez en lugar de esperar un timeout en cada pedido.
/// Redis implementation. Invalidation bumps a per-space version counter instead of deleting keys one by one:
/// old entries become unreachable and expire by TTL. Redis down means a cache miss, never an error (fail open).
/// Implementación con Redis. Invalidar sube un contador de versión por espacio en vez de borrar claves una a una:
/// las entradas viejas quedan inalcanzables y vencen por TTL. Redis caído es un miss, nunca un error (falla abierto).
/// </summary>
internal sealed partial class RedisAvailabilityCache(IConnectionMultiplexer redis, ILogger<RedisAvailabilityCache> logger, ResiliencePipeline? pipeline = null) : IAvailabilityCache, IDisposable
{
    private readonly ResiliencePipeline _pipeline = pipeline ?? ResiliencePipeline.Empty;

    /// <summary>The pipeline Faro uses: 300 ms per call; opens after 3 calls with at least half failing in 10 s; stays open 15 s. / El pipeline de Faro: 300 ms por llamada; abre tras 3 llamadas con al menos la mitad fallando en 10 s; queda abierto 15 s.</summary>
    public static ResiliencePipeline CreatePipeline(TimeProvider clock) => new ResiliencePipelineBuilder { TimeProvider = clock }
        .AddTimeout(TimeSpan.FromMilliseconds(300))
        .AddCircuitBreaker(new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = 3,
            SamplingDuration = TimeSpan.FromSeconds(10),
            BreakDuration = TimeSpan.FromSeconds(15),
            ShouldHandle = new PredicateBuilder().Handle<Exception>(),
        })
        .Build();

    public void Dispose() => redis.Dispose();

    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct)
    {
        try
        {
            return await _pipeline.ExecuteAsync(async _ =>
            {
                var db = redis.GetDatabase();
                var key = await KeyAsync(db, tenantId, spaceId, day, durationMinutes).ConfigureAwait(false);
                var hit = await db.StringGetAsync(key).ConfigureAwait(false);
                return hit.HasValue ? JsonSerializer.Deserialize<SpaceAvailability>((string)hit!, Json) : null;
            }, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Cache failure must never fail the request. / Un fallo de la caché nunca debe romper el pedido.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "get", ex);
            return null;
        }
    }

    public async Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct)
    {
        try
        {
            await _pipeline.ExecuteAsync(async _ =>
            {
                var db = redis.GetDatabase();
                var key = await KeyAsync(db, tenantId, spaceId, day, durationMinutes).ConfigureAwait(false);
                await db.StringSetAsync(key, JsonSerializer.Serialize(value, Json), Ttl).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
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
            await _pipeline.ExecuteAsync(async _ => await redis.GetDatabase().StringIncrementAsync(VersionKey(tenantId, spaceId)).ConfigureAwait(false), ct).ConfigureAwait(false);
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

    private static async Task<string> KeyAsync(IDatabase db, Guid tenantId, Guid spaceId, DateOnly day, int duration)
    {
        var version = (long?)await db.StringGetAsync(VersionKey(tenantId, spaceId)).ConfigureAwait(false) ?? 0;
        return $"faro:avail:{tenantId:N}:{spaceId:N}:v{version}:{day:yyyy-MM-dd}:{duration}";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Availability cache {Operation} failed; going to the database")]
    private static partial void LogFailure(ILogger logger, string operation, Exception ex);
}
