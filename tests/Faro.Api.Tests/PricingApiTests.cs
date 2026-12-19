using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace Faro.Api.Tests;

// Booking price over HTTP: UC-01 (priced Pending booking), UC-02, BR-22 to BR-28.
// Precio de la reserva por HTTP: UC-01 (reserva Pendiente con precio), UC-02, BR-22 a BR-28.
public sealed class PricingApiTests : IClassFixture<SharedApi>, IAsyncLifetime
{
    private readonly ApiFactory _factory;
    private readonly HttpClient _http;

    // One API for the whole class; Respawn empties the data before each test (step 7, gaps). / Una API para toda la clase; Respawn vacía los datos antes de cada test.
    public PricingApiTests(SharedApi api)
    {
        ArgumentNullException.ThrowIfNull(api);
        _factory = api.Factory;
        _http = api.Http;
    }

    public ValueTask InitializeAsync() => new(_factory.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Created_booking_carries_its_price_with_every_step()
    {
        var s = await _factory.SeedAsync(_http);

        // Booth 800/h, Tuesday 10:00-11:00 is peak: 800 + 160 = 960, VAT 201.60, total 1161.60.
        var response = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, 10), ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var price = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("price");
        price.GetProperty("total").GetDecimal().ShouldBe(1161.60m);
        price.GetProperty("netAmount").GetDecimal().ShouldBe(960m);
        price.GetProperty("currency").GetString().ShouldBe("Ars");
        var lines = price.GetProperty("lines").EnumerateArray().ToList();
        lines.Select(l => l.GetProperty("kind").GetString()).ShouldBe(["Base", "PeakSurcharge", "IncludedHours", "Discount", "Vat", "Rounding"]);
        lines.Sum(l => l.GetProperty("amount").GetDecimal()).ShouldBe(price.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Member_plan_discount_and_included_hours_reach_the_price()
    {
        var s = await _factory.SeedAsync(_http);
        var plan = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/plans", new { name = "Equipo", monthlyPrice = 90000, includedRoomHours = 1, discountRate = 0.2 });
        var member = await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/members", new { name = "Con Plan", email = "plan@example.test", planId = plan.Id });

        // Room 5000/h, 10:00-12:00 all peak: 12000; 1 h covered (-6000); 20% on 6000 (-1200); 4800 + VAT 1008 = 5808.00
        var response = await _http.PostAsJsonAsync($"{s.Url}/bookings", new
        {
            memberId = member.Id,
            spaceId = s.Room,
            start = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(-3)),
            end = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.FromHours(-3)),
        }, ApiFactory.Json);

        var price = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("price");
        price.GetProperty("total").GetDecimal().ShouldBe(5808.00m);
        price.GetProperty("includedHoursCovered").GetDecimal().ShouldBe(1m);
    }

    [Fact]
    public async Task Promo_code_is_applied_counted_on_confirm_and_capped()
    {
        var s = await _factory.SeedAsync(_http);
        (await _http.PostAsJsonAsync($"{s.Url}/promo-codes", new
        {
            code = "verano10",
            discountRate = 0.1,
            validFrom = ApiFactory.Now.AddDays(-1),
            validUntil = ApiFactory.Now.AddDays(10),
            maxUses = 1,
        }, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var first = await _http.PostAsJsonAsync($"{s.Url}/bookings", Promo(s, s.Booth, s.Member, 9, "VERANO10"), ApiFactory.Json);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var firstBody = await first.Content.ReadFromJsonAsync<JsonElement>();
        firstBody.GetProperty("promoCode").GetString().ShouldBe("VERANO10");
        // 800 - 80 = 720; VAT 151.20; 871.20
        firstBody.GetProperty("price").GetProperty("total").GetDecimal().ShouldBe(871.20m);

        var second = await _http.PostAsJsonAsync($"{s.Url}/bookings", Promo(s, s.Booth, s.Member2, 12, "verano10"), ApiFactory.Json);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);

        var firstId = firstBody.GetProperty("id").GetString();
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        await ApiFactory.ConfirmAsync(_http, s.Url, Guid.Parse(firstId!)); // redeems the promo when the payment is approved / canjea el código cuando se aprueba el pago

        var exhausted = await _http.PostAsync($"{s.Url}/bookings/{secondId}/confirm", null);
        exhausted.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await exhausted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("PromoCodeExhausted");
    }

    [Fact]
    public async Task Unknown_promo_code_is_a_422_and_a_duplicated_code_is_a_409()
    {
        var s = await _factory.SeedAsync(_http);

        var unknown = await _http.PostAsJsonAsync($"{s.Url}/bookings", Promo(s, s.Booth, s.Member, 9, "NOPE"), ApiFactory.Json);
        unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().ShouldBe("PromoCodeInvalid");

        var promo = new { code = "DUP", discountRate = 0.1, validFrom = ApiFactory.Now, validUntil = ApiFactory.Now.AddDays(5), maxUses = 3 };
        (await _http.PostAsJsonAsync($"{s.Url}/promo-codes", promo, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await _http.PostAsJsonAsync($"{s.Url}/promo-codes", promo, ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Member_with_an_unknown_plan_is_a_404()
    {
        var s = await _factory.SeedAsync(_http);

        var response = await _http.PostAsJsonAsync($"{s.Url}/members", new { name = "X", email = "x@example.test", planId = Guid.NewGuid() }, ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static object Promo(Seed s, Guid spaceId, Guid memberId, int hour, string promoCode) => new
    {
        memberId,
        spaceId,
        start = new DateTimeOffset(2026, 12, 8, hour, 0, 0, TimeSpan.FromHours(-3)),
        end = new DateTimeOffset(2026, 12, 8, hour + 1, 0, 0, TimeSpan.FromHours(-3)),
        promoCode,
    };
}
