using System.Reflection;
using Faro.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using StackExchange.Redis;

namespace Faro.Api.Tests;

/// <summary>
/// UC-202, NFR-106: with Redis down the availability cache answers "miss" and, after a few failures, stops calling Redis until the break time passes.
/// UC-202, NFR-106: con Redis caído la caché de disponibilidad responde "miss" y, tras unos fallos, deja de llamar a Redis hasta que pase el tiempo de corte.
/// </summary>
public sealed class RedisResilienceTests
{
    [Fact]
    public async Task The_circuit_opens_after_three_failures_and_closes_again_after_the_break()
    {
        var clock = new FakeTimeProvider();
#pragma warning disable CA2000 // The cache owns and disposes it. / La caché lo posee y lo libera.
        var down = DispatchProxy.Create<IConnectionMultiplexer, DownMultiplexer>();
#pragma warning restore CA2000
        var counter = (DownMultiplexer)(object)down;
        using var cache = new RedisAvailabilityCache(down, NullLogger<RedisAvailabilityCache>.Instance, RedisAvailabilityCache.CreatePipeline(clock));
        var tenant = Guid.NewGuid();
        var space = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 7);

        for (var i = 0; i < 3; i++)
        {
            (await cache.GetAsync(tenant, space, day, 60, CancellationToken.None)).ShouldBeNull();
        }

        counter.Calls.ShouldBe(3);

        // Circuit open: no call reaches Redis. / Circuito abierto: ninguna llamada llega a Redis.
        (await cache.GetAsync(tenant, space, day, 60, CancellationToken.None)).ShouldBeNull();
        await cache.InvalidateSpaceAsync(tenant, space, CancellationToken.None);
        counter.Calls.ShouldBe(3);

        clock.Advance(TimeSpan.FromSeconds(16));
        (await cache.GetAsync(tenant, space, day, 60, CancellationToken.None)).ShouldBeNull();
        counter.Calls.ShouldBe(4); // half-open: one probe goes through / semiabierto: pasa una sonda
    }
}

/// <summary>A Redis that fails every call and counts them. / Un Redis que falla en cada llamada y las cuenta.</summary>
#pragma warning disable CA1852 // DispatchProxy generates a subclass: it cannot be sealed. / DispatchProxy genera una subclase: no puede ser sealed.
internal class DownMultiplexer : DispatchProxy
{
    public int Calls { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == nameof(IConnectionMultiplexer.GetDatabase))
        {
            Calls++;
            throw new InvalidOperationException("redis is down");
        }

        return targetMethod?.ReturnType.IsValueType == true && targetMethod.ReturnType != typeof(void) ? Activator.CreateInstance(targetMethod.ReturnType) : null;
    }
}
#pragma warning restore CA1852
