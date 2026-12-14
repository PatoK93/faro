using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-110, UC-111, NFR-51: one request is one trace across the API, the outbox, the broker and Billing, and the correlation id is the trace id.
/// UC-110, UC-111, NFR-51: una request es una traza a través de la API, el outbox, el broker y Facturación, y el id de correlación es el trace id.
/// </summary>
public sealed class TelemetryTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;
    private readonly ConcurrentBag<Activity> _activities = [];
    private readonly ActivityListener _listener;

    public TelemetryTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _activities.Add,
        };
        ActivitySource.AddActivityListener(_listener);
        _http = _factory.CreateClient();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Confirming_a_booking_is_one_trace_from_the_request_to_the_payment_reply_and_the_header_is_the_trace_id()
    {
        var s = await _factory.SeedPricedAsync(_http, 100.00m);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17), ApiFactory.Json);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var confirm = await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null);
        confirm.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var correlation = confirm.Headers.GetValues("X-Correlation-Id").Single();
        await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment");

        // The correlation id of a request without an inbound one is its trace id (UC-110). / Sin id entrante, el id de correlación es el trace id (UC-110).
        var trace = _activities.Where(a => a.TraceId.ToString() == correlation).ToList();
        trace.ShouldNotBeEmpty();
        var names = trace.Select(a => a.DisplayName).ToList();
        names.ShouldContain(n => n.StartsWith("outbox publish ", StringComparison.Ordinal));
        names.ShouldContain("process ChargeBookingRequested");
        names.ShouldContain("process BookingPaymentApproved");
        trace.Where(a => a.Kind == ActivityKind.Consumer).ShouldAllBe(a => a.GetTagItem("faro.tenant_id") != null);
    }

    [Fact]
    public async Task An_inbound_correlation_id_is_kept_and_echoed()
    {
        var s = await _factory.SeedPricedAsync(_http, 100.00m);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{s.Url}/spaces");
        request.Headers.Add("X-Correlation-Id", "abc-123");
        using var response = await _http.SendAsync(request);

        response.Headers.GetValues("X-Correlation-Id").Single().ShouldBe("abc-123");
    }
}
