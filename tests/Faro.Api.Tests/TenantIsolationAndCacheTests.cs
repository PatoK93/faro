using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Api.Contracts;
using Faro.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>UC-31 (tenant isolation) and UC-32 (availability cache). / UC-31 (aislamiento por tenant) y UC-32 (caché de disponibilidad).</summary>
public sealed class TenantIsolationAndCacheTests
{
    [Fact]
    public async Task One_tenant_cannot_read_list_or_write_the_data_of_another()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);
        var booking = await ApiFactory.PostAsync<IdOnly>(http, $"{a.Url}/bookings", ApiFactory.Booking(a, a.Room, a.Member, 10));

        // Through the API: tenant B sees none of A's resources, and cannot use them. / Por la API: B no ve nada de A ni puede usarlo.
        (await http.GetAsync($"{b.Url}/bookings/{booking.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync($"{b.Url}/spaces/{a.Room}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.PostAsync($"{b.Url}/bookings/{booking.Id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.PostAsJsonAsync($"{b.Url}/bookings", ApiFactory.Booking(b, a.Room, a.Member, 12), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var list = await http.GetFromJsonAsync<JsonElement>($"{b.Url}/bookings");
        list.GetProperty("total").GetInt32().ShouldBe(0);

        // Through the database: the global filter is what enforces it. / Por la base: lo garantiza el filtro global.
        (await factory.InDbAsync(a.Tenant, db => db.Bookings.CountAsync())).ShouldBe(1);
        (await factory.InDbAsync(b.Tenant, db => db.Bookings.CountAsync())).ShouldBe(0);
        (await factory.InDbAsync(b.Tenant, db => db.Spaces.CountAsync(sp => sp.Id == new Faro.Domain.SpaceId(a.Room)))).ShouldBe(0);
        (await factory.InDbAsync(Guid.Empty, db => db.Bookings.CountAsync())).ShouldBe(0); // no tenant set: sees nothing
    }

    [Fact]
    public async Task Availability_is_cached_and_a_new_booking_invalidates_it()
    {
        var cache = new FakeCache();
        using var factory = new ApiFactory { Cache = cache };
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        var url = $"{s.Url}/availability?spaceId={s.Room}&date=2026-12-08&durationMinutes=60";

        var first = await http.GetFromJsonAsync<AvailabilityResponse>(url, ApiFactory.Json);
        var second = await http.GetFromJsonAsync<AvailabilityResponse>(url, ApiFactory.Json);
        cache.Hits.ShouldBe(1);
        second!.Spaces[0].Slots.Count.ShouldBe(first!.Spaces[0].Slots.Count);

        (await http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json)).EnsureSuccessStatusCode();
        var after = await http.GetFromJsonAsync<AvailabilityResponse>(url, ApiFactory.Json);
        after!.Spaces[0].Slots.Count.ShouldBeLessThan(first.Spaces[0].Slots.Count);
        cache.Invalidations.ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Redis_cache_stores_per_tenant_and_a_booking_bumps_the_version()
    {
        const string Redis = "127.0.0.1:6379,connectTimeout=3000,abortConnect=false";
        // Probe with abortConnect=true so a missing Redis throws instead of returning a half-open multiplexer.
        // El probe usa abortConnect=true: sin Redis lanza error en vez de devolver una conexión a medias.
        ConnectionMultiplexer? probe = null;
        try
        {
            probe = await ConnectionMultiplexer.ConnectAsync("127.0.0.1:6379,connectTimeout=3000");
        }
        catch (RedisConnectionException)
        {
            // handled by the skip below / lo maneja el skip de abajo
        }

        Assert.SkipUnless(probe is not null, "Redis (Memurai) is not running on 127.0.0.1:6379.");
        using var probeScope = probe;

        using var factory = new ApiFactory().With("Redis:Enabled", "true").With("Redis:ConnectionString", Redis);
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        var url = $"{s.Url}/availability?spaceId={s.Room}&date=2026-12-08&durationMinutes=60";
        var db = probe!.GetDatabase();
        var tenantKey = s.Tenant.ToString("N");
        var versionKey = $"faro:avail:ver:{tenantKey}:{s.Room:N}";

        (await http.GetAsync(url)).EnsureSuccessStatusCode();
        var keys = new List<RedisKey>();
        await foreach (var key in probe.GetServer(probe.GetEndPoints()[0]).KeysAsync(pattern: $"faro:avail:{tenantKey}:*"))
        {
            keys.Add(key);
        }

        keys.Count.ShouldBe(1);
        (await db.KeyTimeToLiveAsync(keys[0]))!.Value.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(30));

        (await http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json)).EnsureSuccessStatusCode();
        ((long)await db.StringGetAsync(versionKey)).ShouldBe(1);
    }

    private sealed class FakeCache : IAvailabilityCache
    {
        private readonly Dictionary<string, SpaceAvailabilityResponse> _items = [];
        private readonly Dictionary<(Guid, Guid), int> _versions = [];

        public int Hits { get; private set; }

        public int Invalidations { get; private set; }

        public Task<SpaceAvailabilityResponse?> GetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, CancellationToken ct)
        {
            if (_items.TryGetValue(Key(tenantId, spaceId, date, durationMinutes), out var hit))
            {
                Hits++;
                return Task.FromResult<SpaceAvailabilityResponse?>(hit);
            }

            return Task.FromResult<SpaceAvailabilityResponse?>(null);
        }

        public Task SetAsync(Guid tenantId, Guid spaceId, DateOnly date, int durationMinutes, SpaceAvailabilityResponse value, CancellationToken ct)
        {
            _items[Key(tenantId, spaceId, date, durationMinutes)] = value;
            return Task.CompletedTask;
        }

        public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
        {
            Invalidations++;
            _versions[(tenantId, spaceId)] = _versions.GetValueOrDefault((tenantId, spaceId)) + 1;
            return Task.CompletedTask;
        }

        private string Key(Guid t, Guid s, DateOnly d, int m) => $"{t}:{s}:v{_versions.GetValueOrDefault((t, s))}:{d}:{m}";
    }
}
