using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Bookings.Contracts;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-191, UC-192, NFR-99 and NFR-100: every booking status change leaves one BookingStatusChanged event in the outbox, it reaches analytics.events, it survives a broker
/// outage, and it carries only the agreed fields (no personal data).
/// UC-191, UC-192, NFR-99 y NFR-100: cada cambio de estado de una reserva deja un evento BookingStatusChanged en el outbox, llega a analytics.events, sobrevive a una
/// caída del broker y lleva solo los campos acordados (sin datos personales).
/// </summary>
public sealed class AnalyticsEventsTests : IDisposable
{
    private static readonly string[] ContractFields =
    [
        "tenantId", "bookingId", "memberId", "locationId", "locationName", "spaceId", "spaceName", "spaceType", "status", "startsAt", "endsAt",
        "attendees", "net", "vat", "total", "currency", "refundAmount", "occurredAt",
    ];

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public AnalyticsEventsTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Approved_payment_sends_one_Confirmed_event_with_exactly_the_contract_fields()
    {
        var s = await _factory.SeedPricedAsync(_http, 100.00m);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var sent = await EventsAsync(s.Tenant, published: true);

        var evt = sent.ShouldHaveSingleItem();
        evt.Queue.ShouldBe(AnalyticsQueues.Events);
        var payload = JsonDocument.Parse(evt.Payload).RootElement;
        payload.EnumerateObject().Select(p => p.Name).Order().ShouldBe(ContractFields.Order()); // UC-192, NFR-100: nothing else travels / nada más viaja
        payload.GetProperty("status").GetString().ShouldBe(AnalyticsStatus.Confirmed);
        payload.GetProperty("bookingId").GetGuid().ShouldBe(id);
        payload.GetProperty("total").GetDecimal().ShouldBe(100.00m);
    }

    [Fact]
    public async Task Declined_payment_sends_one_Cancelled_event()
    {
        var s = await _factory.SeedPricedAsync(_http, 100.13m);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var sent = await EventsAsync(s.Tenant, published: true);

        JsonDocument.Parse(sent.ShouldHaveSingleItem().Payload).RootElement.GetProperty("status").GetString().ShouldBe(AnalyticsStatus.Cancelled);
    }

    [Fact]
    public async Task With_the_broker_down_the_cancellation_works_and_the_event_goes_out_when_it_comes_back()
    {
        var s = await _factory.SeedAsync(_http);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        _factory.Broker.Down = true;

        var response = await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Viaje" }, ApiFactory.Json);
        response.StatusCode.ShouldBe(HttpStatusCode.OK); // NFR-99: the booking does not depend on the broker / la reserva no depende del broker
        await Task.Delay(300);
        (await EventsAsync(s.Tenant, published: false)).ShouldHaveSingleItem();

        _factory.Broker.Down = false;
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until && (await EventsAsync(s.Tenant, published: true)).Count == 0)
        {
            await Task.Delay(200);
        }

        (await EventsAsync(s.Tenant, published: true)).ShouldHaveSingleItem();
        _factory.Broker.Pending(AnalyticsQueues.Events).ShouldBeGreaterThanOrEqualTo(1);
    }

    private async Task<List<OutboxMessage>> EventsAsync(Guid tenant, bool published)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        List<OutboxMessage> found;
        do
        {
            found = await _factory.InDbAsync(tenant, db => db.Outbox.Where(o => o.Type == nameof(BookingStatusChanged) && (o.PublishedAt != null) == published).ToListAsync());
            if (found.Count > 0 || !published)
            {
                break;
            }

            await Task.Delay(200);
        }
        while (DateTime.UtcNow < until);
        return found;
    }
}
