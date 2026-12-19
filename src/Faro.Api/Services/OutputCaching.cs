using Microsoft.AspNetCore.OutputCaching;
using Polly;
using StackExchange.Redis;

namespace Faro.Api.Services;

/// <summary>
/// UC-220 (gaps step 5): Redis store for ASP.NET Core output caching. Same promise as the availability cache: a Redis timeout or an open breaker is a miss, never an error.
/// Entries live under <c>faro:oc:</c>; each tag is a Redis set of keys so <see cref="EvictByTagAsync"/> deletes a tenant's catalog in one call.
/// UC-220 (gaps, paso 5): store Redis del output caching de ASP.NET Core. Misma promesa que la caché de disponibilidad: un timeout de Redis o el breaker abierto es un miss,
/// nunca un error. Las entradas viven bajo <c>faro:oc:</c>; cada tag es un set de claves en Redis para que <see cref="EvictByTagAsync"/> borre el catálogo de un tenant de una vez.
/// </summary>
internal sealed partial class RedisOutputCacheStore(IConnectionMultiplexer redis, ILogger<RedisOutputCacheStore> logger, ResiliencePipeline? pipeline = null) : IOutputCacheStore
{
    private static readonly TimeSpan TagTtl = TimeSpan.FromHours(1);
    private readonly ResiliencePipeline _pipeline = pipeline ?? ResiliencePipeline.Empty;

    public async ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            return await _pipeline.ExecuteAsync(async _ => (byte[]?)await redis.GetDatabase().StringGetAsync(EntryKey(key)).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Cache failure must never fail the request. / Un fallo de la caché nunca debe romper el pedido.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "get", ex);
            return null;
        }
    }

    public async ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken)
    {
        try
        {
            await _pipeline.ExecuteAsync(async _ =>
            {
                var db = redis.GetDatabase();
                await db.StringSetAsync(EntryKey(key), value, validFor).ConfigureAwait(false);
                foreach (var tag in tags ?? [])
                {
                    await db.SetAddAsync(TagKey(tag), EntryKey(key)).ConfigureAwait(false);
                    await db.KeyExpireAsync(TagKey(tag), TagTtl).ConfigureAwait(false);
                }
            }, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "set", ex);
        }
    }

    public async ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken)
    {
        try
        {
            await _pipeline.ExecuteAsync(async _ =>
            {
                var db = redis.GetDatabase();
                var keys = await db.SetMembersAsync(TagKey(tag)).ConfigureAwait(false);
                if (keys.Length > 0)
                {
                    await db.KeyDeleteAsync([.. keys.Select(k => (RedisKey)(string)k!)]).ConfigureAwait(false);
                }

                await db.KeyDeleteAsync(TagKey(tag)).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailure(logger, "evict", ex);
        }
    }

    private static string EntryKey(string key) => $"faro:oc:{key}";

    private static string TagKey(string tag) => $"faro:oc:tag:{tag}";

    [LoggerMessage(Level = LogLevel.Warning, Message = "Output cache {Operation} failed; serving without cache")]
    private static partial void LogFailure(ILogger logger, string operation, Exception ex);
}

/// <summary>
/// UC-220: policy for the tenant catalog reads (locations, spaces, plans, cancellation policy). The default policy never caches a request with an Authorization header, and every
/// Faro request has one, so this policy opts in. It runs after authentication and authorization: a caller who may not read the tenant never reaches the cache. The key varies by tenant
/// (route), by query string and by staff or member (a member and an operator can see different lists).
/// UC-220: política para las lecturas del catálogo de un tenant (sedes, espacios, planes, política de cancelación). La política por defecto nunca cachea un pedido con cabecera
/// Authorization y todos los de Faro la traen, así que esta política lo habilita. Corre después de autenticar y autorizar: quien no puede leer el tenant nunca llega a la caché. La clave
/// varía por tenant (ruta), por query string y por personal o miembro (un miembro y un operador pueden ver listas distintas).
/// </summary>
internal sealed class TenantCatalogPolicy : IOutputCachePolicy
{
    public const string Name = "catalog";
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    public static string Tag(object? tenantId) => $"catalog:{tenantId}";

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(context);
        var http = context.HttpContext;
        context.EnableOutputCaching = true;
        context.AllowCacheLookup = true;
        context.AllowCacheStorage = true;
        context.AllowLocking = true;
        context.ResponseExpirationTimeSpan = Ttl;
        context.CacheVaryByRules.QueryKeys = "*";
        context.CacheVaryByRules.VaryByValues["tenant"] = http.GetRouteValue("tenantId")?.ToString() ?? string.Empty;
        context.CacheVaryByRules.VaryByValues["staff"] = http.RequestServices.GetRequiredService<Security.CurrentUser>().IsStaff.ToString();
        context.Tags.Add(Tag(http.GetRouteValue("tenantId")));
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation) => ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(context);
        // Only successful reads are stored; an error must not be replayed for a minute. / Solo se guardan lecturas exitosas; un error no debe repetirse un minuto.
        if (context.HttpContext.Response.StatusCode != StatusCodes.Status200OK)
        {
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// UC-220: after a catalog write succeeds, evict the tenant's cached reads so the next read sees it. The tag is per tenant, so one tenant's write never empties another's cache.
/// UC-220: tras una escritura del catálogo exitosa, borra las lecturas cacheadas del tenant para que la próxima la vea. El tag es por tenant: la escritura de uno no vacía la caché de otro.
/// </summary>
internal sealed class EvictCatalogFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var result = await next(context).ConfigureAwait(false);
        var http = context.HttpContext;
        await http.RequestServices.GetRequiredService<IOutputCacheStore>()
            .EvictByTagAsync(TenantCatalogPolicy.Tag(http.GetRouteValue("tenantId")), http.RequestAborted).ConfigureAwait(false);
        return result;
    }
}

/// <summary>
/// UC-220: in-process store used when Redis is off (single instance, development and tests without Redis). Tags map to the keys they cover.
/// UC-220: store en proceso para cuando Redis está apagado (una sola instancia, desarrollo y tests sin Redis). Los tags apuntan a las claves que cubren.
/// </summary>
internal sealed class InMemoryOutputCacheStore(TimeProvider clock) : IOutputCacheStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (byte[] Value, DateTimeOffset Expires)> _entries = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Collections.Concurrent.ConcurrentDictionary<string, byte>> _tags = new(StringComparer.Ordinal);

    public ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        if (_entries.TryGetValue(key, out var e))
        {
            if (e.Expires > clock.GetUtcNow())
            {
                return ValueTask.FromResult<byte[]?>(e.Value);
            }

            _entries.TryRemove(key, out _);
        }

        return ValueTask.FromResult<byte[]?>(null);
    }

    public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken)
    {
        _entries[key] = (value, clock.GetUtcNow() + validFor);
        foreach (var tag in tags ?? [])
        {
            _tags.GetOrAdd(tag, _ => new(StringComparer.Ordinal))[key] = 0;
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken)
    {
        if (_tags.TryRemove(tag, out var keys))
        {
            foreach (var key in keys.Keys)
            {
                _entries.TryRemove(key, out _);
            }
        }

        return ValueTask.CompletedTask;
    }
}
