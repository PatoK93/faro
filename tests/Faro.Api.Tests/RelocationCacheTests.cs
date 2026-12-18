using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Bookings.Application;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// NFR-111, premise 13: the availability cache must forget a space whenever maintenance or a relocation changes who can book it, or the front would offer slots that are gone.
/// NFR-111, premisa 13: la caché de disponibilidad tiene que olvidar un espacio cada vez que el mantenimiento o una reubicación cambia quién puede reservarlo, o el front ofrecería franjas que ya no existen.
/// </summary>
public sealed class RelocationCacheTests
{
    [Fact]
    public async Task Start_end_and_relocate_invalidate_the_availability_of_the_spaces_they_change()
    {
        var cache = new RecordingCache();
        using var factory = new ApiFactory { Cache = cache };
        using var admin = factory.CreateClient();
        var s = await factory.SeedAsync(admin);
        var room = await admin.GetFromJsonAsync<JsonElement>($"{s.Url}/spaces/{s.Room}", ApiFactory.Json);
        var roomB = (await ApiFactory.PostAsync<IdOnly>(admin, $"{s.Url}/spaces", new { locationId = room.GetProperty("locationId").GetGuid(), name = "Room B", type = "MeetingRoom", capacity = 6, hourlyRate = 5000 })).Id;
        var created = await admin.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        var booking = (await created.Content.ReadFromJsonAsync<JsonElement>(ApiFactory.Json)).GetProperty("id").GetGuid();
        cache.Invalidated.Clear();

        (await admin.PostAsync($"{s.Url}/spaces/{s.Room}/maintenance", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        cache.Invalidated.ShouldContain(s.Room); // the space that stopped taking bookings / el espacio que dejó de aceptar reservas

        cache.Invalidated.Clear();
        (await admin.PostAsJsonAsync($"{s.Url}/bookings/{booking}/relocate", new { spaceId = roomB }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.OK);
        cache.Invalidated.ShouldContain(roomB); // the target lost the slot / el destino perdió la franja
        cache.Invalidated.ShouldContain(s.Room); // the origin got it back / el origen la recuperó

        cache.Invalidated.Clear();
        (await admin.DeleteAsync($"{s.Url}/spaces/{s.Room}/maintenance")).StatusCode.ShouldBe(HttpStatusCode.OK);
        cache.Invalidated.ShouldContain(s.Room);
    }

    private sealed class RecordingCache : IAvailabilityCache
    {
        public List<Guid> Invalidated { get; } = [];

        public Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct) => Task.FromResult<SpaceAvailability?>(null);

        public Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct) => Task.CompletedTask;

        public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
        {
            lock (Invalidated)
            {
                Invalidated.Add(spaceId);
            }

            return Task.CompletedTask;
        }
    }
}
