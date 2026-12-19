using Faro.Api.Infrastructure;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Faro.Api.Services;

/// <summary>
/// One Redis connection shared by the availability cache and the output cache (UC-220). The choice is made when first used, so test and environment overrides apply; null when Redis
/// is off. It starts even if Redis is down: both caches fail open.
/// Una sola conexión a Redis compartida por la caché de disponibilidad y el output cache (UC-220). La elección se hace al usar por primera vez, así valen los overrides de tests y de
/// entorno; null si Redis está apagado. Arranca aunque Redis esté caído: ambas cachés fallan abiertas.
/// </summary>
internal sealed class RedisConnection(IOptions<RedisOptions> options) : IDisposable
{
    private readonly Lazy<IConnectionMultiplexer?> _multiplexer = new(() =>
    {
        var redis = options.Value;
        if (!redis.Enabled || string.IsNullOrWhiteSpace(redis.ConnectionString))
        {
            return null;
        }

        var config = ConfigurationOptions.Parse(redis.ConnectionString);
        config.AbortOnConnectFail = false;
        config.SyncTimeout = 700;
        config.AsyncTimeout = 700;
        return ConnectionMultiplexer.Connect(config);
    });

    public IConnectionMultiplexer? Multiplexer => _multiplexer.Value;

    public void Dispose()
    {
        if (_multiplexer.IsValueCreated)
        {
            _multiplexer.Value?.Dispose();
        }
    }
}
