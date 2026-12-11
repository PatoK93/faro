using System.Net.Http.Json;
using System.Text.Json;
using Faro.Billing.Domain;
using Faro.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-52 after the extraction (ADR-007): Billing is a separate service with its own database, so the monolith and Billing no longer share tables. Confirming
/// ends in one invoice in Billing's database and one notice in the monolith's, and neither tenant sees the other's.
/// UC-52 tras la extracción (ADR-007): Facturación es un servicio aparte con su propia base, así que el monolito y Facturación ya no comparten tablas. Confirmar
/// termina en una factura en la base de Facturación y un aviso en la del monolito, y ningún tenant ve lo del otro.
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
    public async Task Confirming_a_booking_ends_in_one_paid_invoice_in_Billing_and_one_notice_in_the_monolith()
    {
        var s = await _factory.SeedAsync(_http);
        var (id, total) = await CreateAsync(s);

        await ApiFactory.ConfirmAsync(_http, s.Url, id);

        var invoices = await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync());
        var invoice = invoices.ShouldHaveSingleItem();
        invoice.BookingId.ShouldBe(id);
        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.Total.ShouldBe(total);
        invoice.Number.ShouldBe("A-0000001");
        var notices = await _factory.InDbAsync(s.Tenant, db => db.Notifications.ToListAsync());
        notices.ShouldHaveSingleItem().Kind.ShouldBe(NotificationKind.BookingConfirmed);
    }

    [Fact]
    public async Task Cancelling_a_booking_records_a_notice_and_creates_no_invoice()
    {
        var s = await _factory.SeedAsync(_http);
        var (id, _) = await CreateAsync(s);

        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Changed plans" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);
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
        await ApiFactory.ConfirmAsync(_http, a.Url, id);

        (await _factory.Billing.InDbAsync(b.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);
        (await _factory.InDbAsync(b.Tenant, db => db.Notifications.CountAsync())).ShouldBe(0);
        // And over HTTP: tenant B cannot read A's invoice through A's booking id. / Y por HTTP: B no puede leer la factura de A con el id de la reserva de A.
        (await _http.GetAsync($"{b.Url}/bookings/{id}/invoice")).StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_invoice_of_a_booking_is_read_from_the_Billing_service_over_HTTP()
    {
        var s = await _factory.SeedAsync(_http);
        var (id, total) = await CreateAsync(s);
        await ApiFactory.ConfirmAsync(_http, s.Url, id);

        var invoice = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}/invoice");

        invoice.GetProperty("status").GetString().ShouldBe("Paid");
        invoice.GetProperty("number").GetString().ShouldBe("A-0000001");
        invoice.GetProperty("total").GetDecimal().ShouldBe(total);
    }

    private async Task<(Guid Id, decimal Total)> CreateAsync(Seed s)
    {
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        created.EnsureSuccessStatusCode();
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("id").GetGuid(), body.GetProperty("price").GetProperty("total").GetDecimal());
    }
}
