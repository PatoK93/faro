using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using StackExchange.Redis;

namespace Faro.Api.Tests;

/// <summary>
/// Gaps step 5 over the real API and SQL Server. UC-218: bookings by keyset cursor. UC-219: the Idempotency-Key endpoint filter. UC-220: output caching of the tenant catalog with
/// per-tenant invalidation, in memory and in Redis. NFR-113 to NFR-115 are proven here. Each test checks what landed, not only the HTTP answer (premise 13).
/// Gaps paso 5 sobre la API y SQL Server reales. UC-218: reservas por cursor keyset. UC-219: filtro de endpoint de Idempotency-Key. UC-220: output caching del catálogo del tenant
/// con invalidación por tenant, en memoria y en Redis. Acá se prueban NFR-113 a NFR-115. Cada test mira lo que quedó, no solo la respuesta HTTP (premisa 13).
/// </summary>
public sealed class GapsStep5ApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _admin;

    public GapsStep5ApiTests() => _admin = _factory.CreateClient();

    public void Dispose()
    {
        _admin.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Cursor_walks_every_booking_once_in_the_same_order_as_the_offset_listing_even_with_equal_starts()
    {
        var s = await _factory.SeedAsync(_admin);

        // Two bookings share the 10:00 start (room and booth) so the id tie-break is exercised. / Dos reservas comparten el inicio de 10:00 (sala y cabina): se prueba el desempate por id.
        foreach (var (space, member, hour) in new[] { (s.Room, s.Member, 10), (s.Booth, s.Member2, 10), (s.Room, s.Member, 12), (s.Room, s.Member, 14), (s.Room, s.Member2, 16) })
        {
            (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, space, member, hour), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var expected = (await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings?pageSize=100", ApiFactory.Json)).GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()).ToList();
        expected.Count.ShouldBe(5);

        var walked = new List<Guid>();
        string? cursor = null;
        var slices = 0;
        do
        {
            var page = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/feed?limit=2" + (cursor is null ? string.Empty : $"&cursor={cursor}"), ApiFactory.Json);
            walked.AddRange(page.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString();
            slices++;
        }
        while (cursor is not null);

        walked.ShouldBe(expected);
        slices.ShouldBe(3);

        // A booking created between slices never shifts the next slice: the cursor is a position, not a page number. / Una reserva creada entre porciones no corre la siguiente.
        var first = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/feed?limit=2", ApiFactory.Json);
        (await _admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 8), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var second = await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/feed?limit=2&cursor={first.GetProperty("nextCursor").GetString()}", ApiFactory.Json);
        second.GetProperty("items").EnumerateArray().Select(b => b.GetProperty("id").GetGuid()).ShouldBe(expected.Skip(2).Take(2));
    }

    [Fact]
    public async Task Cursor_rejects_a_forged_cursor_and_a_member_cannot_list_someone_elses_bookings()
    {
        var s = await _factory.SeedAsync(_admin);

        (await _admin.GetAsync($"{s.Url}/bookings/feed?cursor=not-a-cursor")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _admin.GetAsync($"{s.Url}/bookings/feed?limit=0")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _admin.GetAsync($"{s.Url}/bookings/feed?limit=101")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var member = _factory.CreateMemberClient(s.Member);
        (await member.GetAsync($"{s.Url}/bookings/feed?memberId={s.Member2}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await member.GetAsync($"{s.Url}/bookings/feed")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("tab\tkey")]
    [InlineData("ñandú")]
    public async Task Idempotency_filter_refuses_a_key_that_is_not_visible_ascii(string key)
    {
        var s = await _factory.SeedAsync(_admin);
        using var request = BookingRequest(s, 10, key);
        (await _admin.SendAsync(request)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _factory.InDbAsync(s.Tenant, db => db.Bookings.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Idempotency_filter_refuses_a_key_over_200_characters_and_a_repeated_header()
    {
        var s = await _factory.SeedAsync(_admin);
        using var tooLong = BookingRequest(s, 10, new string('k', 201));
        (await _admin.SendAsync(tooLong)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var twice = BookingRequest(s, 10, "a");
        twice.Headers.Add("Idempotency-Key", "b");
        (await _admin.SendAsync(twice)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var longest = BookingRequest(s, 10, new string('k', 200));
        (await _admin.SendAsync(longest)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await _factory.InDbAsync(s.Tenant, db => db.Bookings.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Idempotency_replay_returns_the_first_booking_and_another_body_with_the_same_key_is_422()
    {
        var s = await _factory.SeedAsync(_admin);
        using var one = BookingRequest(s, 10, "order-2026-0001");
        var created = await _admin.SendAsync(one);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var firstId = (await created.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("id").GetGuid();

        using var again = BookingRequest(s, 10, "order-2026-0001");
        var replay = await _admin.SendAsync(again);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        replay.Headers.GetValues("Idempotency-Replayed").ShouldBe(["true"]);
        (await replay.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("id").GetGuid().ShouldBe(firstId);

        using var other = BookingRequest(s, 12, "order-2026-0001");
        (await _admin.SendAsync(other)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await _factory.InDbAsync(s.Tenant, db => db.Bookings.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Output_cache_serves_the_catalog_read_and_a_write_evicts_only_that_tenant()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);

        // First read fills the cache; a change made behind the API's back is not seen: that is the cache working. / La primera lectura llena la caché; un cambio a espaldas de la API no se ve: es la caché funcionando.
        (await GetSpaceNameAsync(a)).ShouldBe("Room A");
        (await GetSpaceNameAsync(b)).ShouldBe("Room A");
        await _factory.InDbAsync(a.Tenant, async db =>
        {
            await db.Spaces.ExecuteUpdateAsync(x => x.SetProperty(sp => sp.Name, "Changed in SQL"));
            return 0;
        });
        (await GetSpaceNameAsync(a)).ShouldBe("Room A");

        // Writing through the API evicts tenant A only: B keeps its entry. / Escribir por la API evicta solo al tenant A: B conserva la suya.
        await _factory.InDbAsync(b.Tenant, async db =>
        {
            await db.Spaces.ExecuteUpdateAsync(x => x.SetProperty(sp => sp.Name, "Changed in SQL"));
            return 0;
        });
        var update = await _admin.PutAsJsonAsync($"{a.Url}/spaces/{a.Room}", new { name = "Room A2", capacity = 6, hourlyRate = 5000, attributes = "None" }, ApiFactory.Json);
        update.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetSpaceNameAsync(a)).ShouldBe("Room A2");
        (await GetSpaceNameAsync(b)).ShouldBe("Room A");
    }

    [Fact]
    public async Task Output_cache_never_serves_one_tenants_entry_to_another_and_errors_are_not_cached()
    {
        var a = await _factory.SeedAsync(_admin);
        var b = await _factory.SeedAsync(_admin);
        (await GetSpaceNameAsync(a)).ShouldBe("Room A");

        // Tenant B asking for A's space is a 404 whether or not A's answer is cached. / B pidiendo el espacio de A es 404 haya o no una respuesta de A en la caché.
        (await _admin.GetAsync($"{b.Url}/spaces/{a.Room}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var missing = Guid.NewGuid();
        (await _admin.GetAsync($"{a.Url}/spaces/{missing}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var created = await _admin.PostAsJsonAsync($"{a.Url}/spaces", new { locationId = await LocationIdAsync(a), name = "Late", type = "MeetingRoom", capacity = 4, hourlyRate = 100 }, ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var lateId = (await created.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("id").GetGuid();
        (await _admin.GetAsync($"{a.Url}/spaces/{lateId}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Redis_output_cache_store_keeps_entries_per_key_evicts_by_tag_and_fails_open()
    {
        ConnectionMultiplexer? probe = null;
        try
        {
            probe = await ConnectionMultiplexer.ConnectAsync($"{TestInfra.Redis},connectTimeout=3000");
        }
        catch (RedisConnectionException)
        {
            // handled by the skip below / lo maneja el skip de abajo
        }

        Assert.SkipUnless(probe is not null, $"Redis is not reachable at {TestInfra.Redis}.");
        using var probeScope = probe;
        var store = new RedisOutputCacheStore(probe!, NullLogger<RedisOutputCacheStore>.Instance);
        var tag = $"catalog:{Guid.NewGuid():N}";
        var other = $"catalog:{Guid.NewGuid():N}";

        await store.SetAsync($"k1-{tag}", [1, 2, 3], [tag], TimeSpan.FromSeconds(30), CancellationToken.None);
        await store.SetAsync($"k2-{other}", [9], [other], TimeSpan.FromSeconds(30), CancellationToken.None);
        (await store.GetAsync($"k1-{tag}", CancellationToken.None)).ShouldBe([1, 2, 3]);
        (await probe!.GetDatabase().KeyTimeToLiveAsync($"faro:oc:k1-{tag}"))!.Value.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(30));

        await store.EvictByTagAsync(tag, CancellationToken.None);
        (await store.GetAsync($"k1-{tag}", CancellationToken.None)).ShouldBeNull();
        (await store.GetAsync($"k2-{other}", CancellationToken.None)).ShouldBe([9]);

        // Redis unreachable: a miss and no error, never a failed request. / Redis inalcanzable: un miss y ningún error, nunca un pedido fallido.
        using var dead = await ConnectionMultiplexer.ConnectAsync("127.0.0.1:1,abortConnect=false,connectTimeout=200,syncTimeout=200,asyncTimeout=200");
        var failing = new RedisOutputCacheStore(dead, NullLogger<RedisOutputCacheStore>.Instance);
        (await failing.GetAsync("x", CancellationToken.None)).ShouldBeNull();
        await failing.SetAsync("x", [1], ["t"], TimeSpan.FromSeconds(5), CancellationToken.None);
        await failing.EvictByTagAsync("t", CancellationToken.None);
    }

    private async Task<string> GetSpaceNameAsync(Seed s) =>
        (await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces/{s.Room}", ApiFactory.Json)).GetProperty("name").GetString()!;

    private async Task<Guid> LocationIdAsync(Seed s) =>
        (await _admin.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces/{s.Room}", ApiFactory.Json)).GetProperty("locationId").GetGuid();

    private static HttpRequestMessage BookingRequest(Seed s, int hour, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{s.Url}/bookings") { Content = JsonContent.Create(ApiFactory.Booking(s, s.Room, s.Member, hour), options: ApiFactory.Json) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        return request;
    }
}
