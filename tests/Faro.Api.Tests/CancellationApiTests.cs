using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Faro.Api.Tests;

// Cancellation and refunds over HTTP: UC-03, BR-30 to BR-34.
// Cancelación y reembolsos por HTTP: UC-03, BR-30 a BR-34.
public sealed class CancellationApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public CancellationApiTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    private async Task<string> ConfirmedBoothAsync(Seed s, Guid memberId, int hour = 10)
    {
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, memberId, hour), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        await ApiFactory.ConfirmAsync(_http, s.Url, Guid.Parse(id));
        return id;
    }

    [Fact]
    public async Task Cancel_with_enough_notice_returns_and_stores_the_full_refund()
    {
        var s = await _factory.SeedAsync(_http);
        var id = await ConfirmedBoothAsync(s, s.Member);

        var response = await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Viaje" }, ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().ShouldBe("Cancelled");
        body.GetProperty("refund").GetProperty("amount").GetDecimal().ShouldBe(1161.60m);
        body.GetProperty("refund").GetProperty("rule").GetString().ShouldBe("BR-30");
    }

    [Fact]
    public async Task Refund_preview_does_not_cancel_and_follows_the_clock()
    {
        var s = await _factory.SeedAsync(_http);
        var id = await ConfirmedBoothAsync(s, s.Member);
        _factory.Clock.Advance(TimeSpan.FromHours(15)); // 10 h before the start

        var preview = await _factory.CreateMemberClient(s.Member).GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}/refund-preview");

        preview.GetProperty("rate").GetDecimal().ShouldBe(0.5m);
        preview.GetProperty("amount").GetDecimal().ShouldBe(580.80m);
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}")).GetProperty("status").GetString().ShouldBe("Confirmed");
    }

    [Fact]
    public async Task Operator_cancellation_refunds_everything_and_needs_a_reason()
    {
        var s = await _factory.SeedAsync(_http);
        var id = await ConfirmedBoothAsync(s, s.Member);
        _factory.Clock.Advance(TimeSpan.FromHours(24)); // 1 h before the start

        var missing = await _factory.CreateOperatorClient().PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Obra" }, ApiFactory.Json);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var ok = await _factory.CreateOperatorClient().PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Obra", operatorReason = "Maintenance" }, ApiFactory.Json);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        var refund = (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refund");
        refund.GetProperty("rule").GetString().ShouldBe("BR-33");
        refund.GetProperty("amount").GetDecimal().ShouldBe(1161.60m);
    }

    [Fact]
    public async Task Plan_with_free_cancellation_hours_refunds_everything_inside_its_limit()
    {
        var s = await _factory.SeedAsync(_http);
        var plan = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/plans", new { name = "Dedicado", monthlyPrice = 120000, includedRoomHours = 0, discountRate = 0, freeCancellationHours = 4 });
        var member = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/members", new { name = "Ded", email = "ded@example.test", planId = plan.Id });
        var id = await ConfirmedBoothAsync(s, member.Id);
        _factory.Clock.Advance(TimeSpan.FromHours(20)); // 5 h before the start

        var preview = await _factory.CreateMemberClient(member.Id).GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}/refund-preview");

        preview.GetProperty("rule").GetString().ShouldBe("BR-32");
        preview.GetProperty("amount").GetDecimal().ShouldBe(1161.60m);
    }

    [Fact]
    public async Task Tenant_policy_has_defaults_can_be_changed_and_drives_the_refund()
    {
        var s = await _factory.SeedAsync(_http);
        var defaults = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/cancellation-policy");
        defaults.GetProperty("fullRefundBeyondHours").GetDecimal().ShouldBe(24m);
        defaults.GetProperty("partialRate").GetDecimal().ShouldBe(0.5m);

        (await _http.PutAsJsonAsync($"{s.Url}/cancellation-policy", new { fullRefundBeyondHours = 48, partialRefundFromHours = 4, partialRate = 0.3 }, ApiFactory.Json))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var id = await ConfirmedBoothAsync(s, s.Member); // 25 h of notice: now in the partial tier
        var preview = await _factory.CreateMemberClient(s.Member).GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}/refund-preview");
        preview.GetProperty("amount").GetDecimal().ShouldBe(348.48m);
    }

    [Fact]
    public async Task Invalid_tenant_policy_is_a_400()
    {
        var s = await _factory.SeedAsync(_http);

        (await _http.PutAsJsonAsync($"{s.Url}/cancellation-policy", new { fullRefundBeyondHours = 2, partialRefundFromHours = 2, partialRate = 0.5 }, ApiFactory.Json))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _http.PutAsJsonAsync($"{s.Url}/cancellation-policy", new { fullRefundBeyondHours = 24, partialRefundFromHours = 2, partialRate = 1.5 }, ApiFactory.Json))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unblock_needs_a_reason_and_clears_the_block()
    {
        var s = await _factory.SeedAsync(_http);
        var blocked = await _factory.InDbAsync(s.Tenant, async db =>
        {
            var member = db.Members.Single(m => m.Id == new MemberId(s.Member));
            member.RegisterNoShow(ApiFactory.Now);
            member.RegisterNoShow(ApiFactory.Now);
            member.RegisterNoShow(ApiFactory.Now);
            await db.SaveChangesAsync();
            return member.BlockedUntil;
        });

        blocked.ShouldNotBeNull();

        (await _http.PostAsJsonAsync($"{s.Url}/members/{s.Member}/unblock", new { reason = "" }, ApiFactory.Json))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var ok = await _http.PostAsJsonAsync($"{s.Url}/members/{s.Member}/unblock", new { reason = "Motivo médico" }, ApiFactory.Json);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("blockedUntil").ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
