using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace Faro.Api.Tests;

// UC-227 / BR-52: cancelling a paid booking with a refund issues a credit note linked to its invoice. / Cancelar una reserva pagada con reembolso emite una nota de crédito vinculada a su factura.
public sealed class CreditNoteApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public CreditNoteApiTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    private async Task<string> ConfirmedBoothAsync(Seed s)
    {
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        await ApiFactory.ConfirmAsync(_http, s.Url, Guid.Parse(id));
        return id;
    }

    private async Task<JsonElement> CreditNoteOfAsync(Seed s, string bookingId)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until)
        {
            var response = await _http.GetAsync($"{s.Url}/bookings/{bookingId}/credit-note");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                return await response.Content.ReadFromJsonAsync<JsonElement>();
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("No credit note issued.");
    }

    [Fact]
    public async Task A_refunded_cancellation_issues_a_credit_note_linked_to_the_invoice_for_the_refund()
    {
        var s = await _factory.SeedAsync(_http);
        var id = await ConfirmedBoothAsync(s);
        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Viaje" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        var note = await CreditNoteOfAsync(s, id);

        note.GetProperty("total").GetDecimal().ShouldBe(1161.60m);
        note.GetProperty("number").GetString().ShouldBe("NC-0000001");
        var invoice = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}/invoice", ApiFactory.Json);
        note.GetProperty("invoiceId").GetGuid().ShouldBe(invoice.GetProperty("id").GetGuid());
        note.GetProperty("invoiceNumber").GetString().ShouldBe(invoice.GetProperty("number").GetString());
        invoice.GetProperty("status").GetString().ShouldBe("Paid"); // BR-51: the invoice is not edited / la factura no se edita
    }

    [Fact]
    public async Task A_booking_cancelled_without_a_refund_has_no_credit_note()
    {
        var s = await _factory.SeedAsync(_http);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Viaje" }, ApiFactory.Json)).EnsureSuccessStatusCode();
        await Task.Delay(500);

        (await _http.GetAsync($"{s.Url}/bookings/{id}/credit-note")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Two_credit_notes_of_one_tenant_get_correlative_numbers_without_gaps()
    {
        var s = await _factory.SeedAsync(_http);
        var first = await ConfirmedBoothAsync(s);
        var secondCreated = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 14), ApiFactory.Json);
        var second = (await secondCreated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        await ApiFactory.ConfirmAsync(_http, s.Url, Guid.Parse(second));
        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{first}/cancel", new { reason = "a" }, ApiFactory.Json)).EnsureSuccessStatusCode();
        (await _factory.CreateMemberClient(s.Member2).PostAsJsonAsync($"{s.Url}/bookings/{second}/cancel", new { reason = "b" }, ApiFactory.Json)).EnsureSuccessStatusCode();

        var numbers = new[] { (await CreditNoteOfAsync(s, first)).GetProperty("number").GetString(), (await CreditNoteOfAsync(s, second)).GetProperty("number").GetString() };

        numbers.Order().ShouldBe(["NC-0000001", "NC-0000002"]);
    }
}
