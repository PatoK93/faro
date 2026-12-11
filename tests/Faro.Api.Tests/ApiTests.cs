using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Faro.Api.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public ApiTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Booking_flow_creates_confirms_and_reads_back()
    {
        var s = await _factory.SeedAsync(_http);

        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var booking = (await created.Content.ReadFromJsonAsync<JsonElement>())!;
        booking.GetProperty("status").GetString().ShouldBe("Pending");
        created.Headers.Location!.ToString().ShouldEndWith(booking.GetProperty("id").GetString()!);

        var id = booking.GetProperty("id").GetString();
        var confirmed = await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null);
        confirmed.StatusCode.ShouldBe(HttpStatusCode.Accepted); // the saga runs: the booking stays Pending until the payment is approved / la saga corre: la reserva sigue Pendiente hasta que se aprueba el pago

        var read = await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("status").GetString() != "Pending");
        read.GetProperty("status").GetString().ShouldBe("Confirmed");
        read.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        read.GetProperty("invoiceNumber").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Invalid_body_returns_400_validation_problem()
    {
        var response = await _http.PostAsJsonAsync("/api/v1/tenants", new { name = "", currency = "Ars" }, ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("errors").EnumerateObject().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Unknown_tenant_returns_404_problem()
    {
        var response = await _http.GetAsync($"/api/v1/tenants/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("type").GetString().ShouldBe("urn:faro:problem:not-found");
    }

    [Fact]
    public async Task Double_booking_returns_409_with_stable_code_and_rule()
    {
        var s = await _factory.SeedAsync(_http);
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json)).EnsureSuccessStatusCode();

        var clash = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 10), ApiFactory.Json);

        clash.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await clash.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe("SpaceNotAvailable");
        problem.GetProperty("rule").GetString().ShouldBe("BR-06");
    }

    [Fact]
    public async Task Rule_violation_outside_opening_hours_returns_422()
    {
        var s = await _factory.SeedAsync(_http);

        var response = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 21), ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("code").GetString().ShouldBe("OutsideOpeningHours");
    }

    [Fact]
    public async Task Member_of_another_tenant_is_not_found()
    {
        var a = await _factory.SeedAsync(_http);
        var b = await _factory.SeedAsync(_http);

        var response = await _http.PostAsJsonAsync($"{b.Url}/bookings", ApiFactory.Booking(b, b.Room, a.Member, 10), ApiFactory.Json);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Same_idempotency_key_replays_the_first_answer()
    {
        var s = await _factory.SeedAsync(_http);
        var body = ApiFactory.Booking(s, s.Room, s.Member, 10);

        var first = await Post(body, "key-1");
        var second = await Post(body, "key-1");

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.Headers.GetValues("Idempotency-Replayed").ShouldContain("true");
        (await second.Content.ReadAsStringAsync()).ShouldBe(await first.Content.ReadAsStringAsync());
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings")).GetProperty("total").GetInt32().ShouldBe(1);

        var other = await Post(ApiFactory.Booking(s, s.Booth, s.Member2, 12), "key-1");
        other.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        async Task<HttpResponseMessage> Post(object payload, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{s.Url}/bookings") { Content = JsonContent.Create(payload, options: ApiFactory.Json) };
            request.Headers.Add("Idempotency-Key", key);
            return await _http.SendAsync(request);
        }
    }

    [Fact]
    public async Task Listing_is_paginated_and_validates_page_size()
    {
        var s = await _factory.SeedAsync(_http);
        for (var hour = 9; hour < 14; hour++)
        {
            (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, hour), ApiFactory.Json)).EnsureSuccessStatusCode();
        }

        var page = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings?page=2&pageSize=2");
        page.GetProperty("items").GetArrayLength().ShouldBe(2);
        page.GetProperty("total").GetInt32().ShouldBe(5);

        (await _http.GetAsync($"{s.Url}/bookings?pageSize=1000")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rate_limit_returns_429_problem_with_retry_after()
    {
        using var limited = new ApiFactory().With("RateLimiting:PermitLimit", "2");
        // The limit is per token subject (UC-75): one signed-in client, one budget. / El límite es por sujeto del token (UC-75): un cliente con sesión, un presupuesto.
        var tenant = Guid.NewGuid();
        using var http = limited.CreateClientWithToken(TestTokens.Issue(tenant, Roles.TenantAdmin, subject: "the-same-client"));

        (await http.GetAsync($"/api/v1/tenants/{tenant}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync($"/api/v1/tenants/{tenant}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var third = await http.GetAsync($"/api/v1/tenants/{tenant}");

        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        third.Headers.Contains("Retry-After").ShouldBeTrue();
    }

    [Fact]
    public async Task Unsupported_api_version_is_rejected()
    {
        var response = await _http.GetAsync($"/api/v9/tenants/{Guid.NewGuid()}");

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OpenApi_document_lists_the_booking_endpoints()
    {
        var doc = await _http.GetStringAsync("/openapi/v1.json");

        doc.ShouldContain("/api/v1/tenants/{tenantId}/bookings");
    }

    [Fact]
    public async Task Sweeper_expires_pending_bookings_after_15_minutes()
    {
        var s = await _factory.SeedAsync(_http);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();

        _factory.Clock.Advance(TimeSpan.FromMinutes(16));

        var status = "Pending";
        for (var i = 0; i < 100 && status == "Pending"; i++)
        {
            await Task.Delay(50);
            status = (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}")).GetProperty("status").GetString();
        }

        status.ShouldBe("Expired");
    }

    [Fact]
    public async Task Sweeper_marks_no_show_when_the_check_in_window_closes_and_counts_it_on_the_member()
    {
        var s = await _factory.SeedAsync(_http);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        await ApiFactory.ConfirmAsync(_http, s.Url, Guid.Parse(id!));

        // Booking starts Tuesday 10:00 local (13:00 UTC); the window closes 30 minutes later.
        _factory.Clock.Advance(TimeSpan.FromHours(25) + TimeSpan.FromMinutes(31));

        var status = "Confirmed";
        for (var i = 0; i < 100 && status == "Confirmed"; i++)
        {
            await Task.Delay(50);
            status = (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}")).GetProperty("status").GetString();
        }

        status.ShouldBe("NoShow");
        var noShows = await _factory.InDbAsync(s.Tenant, db => Task.FromResult(db.Members.Single(m => m.Id == new MemberId(s.Member)).NoShowCount));
        noShows.ShouldBe(1);
    }
}
