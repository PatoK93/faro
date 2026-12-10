using System.Net.Http.Json;
using System.Text.Json;
using Faro.Billing.Domain;
using Faro.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-52: confirming or cancelling a booking publishes an event; Billing and Notifications react without Bookings calling them.
/// UC-52: confirmar o cancelar una reserva publica un evento; Facturación y Notificaciones reaccionan sin que Reservas las llame.
/// </summary>
public sealed class ModuleEventsTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public ModuleEventsTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Confirming_a_booking_creates_one_draft_invoice_and_one_notice()
    {
        var s = await _factory.SeedAsync(_http);
        var (id, total) = await CreateAsync(s);

        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).EnsureSuccessStatusCode();

        var invoices = await _factory.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync());
        var invoice = invoices.ShouldHaveSingleItem();
        invoice.BookingId.ShouldBe(id);
        invoice.Status.ShouldBe(InvoiceStatus.Draft);
        invoice.Total.ShouldBe(total);
        var notices = await _factory.InDbAsync(s.Tenant, db => db.Notifications.ToListAsync());
        notices.ShouldHaveSingleItem().Kind.ShouldBe(NotificationKind.BookingConfirmed);
    }

    [Fact]
    public async Task Cancelling_a_booking_records_a_notice_and_creates_no_invoice()
    {
        var s = await _factory.SeedAsync(_http);
        var (id, _) = await CreateAsync(s);

        (await _http.PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Changed plans" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        (await _factory.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);
        var notices = await _factory.InDbAsync(s.Tenant, db => db.Notifications.ToListAsync());
        var notice = notices.ShouldHaveSingleItem();
        notice.Kind.ShouldBe(NotificationKind.BookingCancelled);
        notice.BookingId.ShouldBe(id);
    }

    [Fact]
    public async Task Another_tenant_does_not_see_the_invoice_or_the_notice()
    {
        var a = await _factory.SeedAsync(_http);
        var b = await _factory.SeedAsync(_http);
        var (id, _) = await CreateAsync(a);
        (await _http.PostAsync($"{a.Url}/bookings/{id}/confirm", null)).EnsureSuccessStatusCode();

        (await _factory.InDbAsync(b.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);
        (await _factory.InDbAsync(b.Tenant, db => db.Notifications.CountAsync())).ShouldBe(0);
    }

    private async Task<(Guid Id, decimal Total)> CreateAsync(Seed s)
    {
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        created.EnsureSuccessStatusCode();
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("price").GetProperty("total").GetDecimal());
    }
}
