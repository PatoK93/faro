using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Bookings.Application;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

// ADR-036 / UC-226: the feed read model is projected in the same transaction as the booking change. / El modelo de lectura se proyecta en la misma transacción que el cambio de la reserva.
public sealed class BookingFeedReadModelTests : IClassFixture<SharedApi>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _http;

    public BookingFeedReadModelTests(SharedApi api)
    {
        ArgumentNullException.ThrowIfNull(api);
        _factory = api.Factory;
        _http = api.Http;
    }

    public ValueTask InitializeAsync() => new(_factory.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task A_created_booking_gets_a_row_and_a_cancelled_one_changes_its_status()
    {
        var s = await _factory.SeedAsync(_http);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 9), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var rows = await _factory.InDbAsync(s.Tenant, db => db.BookingFeed.AsNoTracking().ToListAsync());
        rows.ShouldHaveSingleItem().Status.ShouldBe(BookingStatus.Pending);
        rows[0].BookingId.ShouldBe(id);

        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "test" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        var after = await _factory.InDbAsync(s.Tenant, db => db.BookingFeed.AsNoTracking().ToListAsync());
        after.ShouldHaveSingleItem().Status.ShouldBe(BookingStatus.Cancelled);
    }

    [Fact]
    public async Task The_feed_filters_by_status_through_the_read_model()
    {
        var s = await _factory.SeedAsync(_http);
        var first = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 9));
        await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 11));
        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{first.Id}/cancel", new { reason = "test" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        var page = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/feed?status=Pending&limit=10", ApiFactory.Json);

        page.GetProperty("items").GetArrayLength().ShouldBe(1);
    }
}
