using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Billing.Contracts;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-64 and UC-65, NFR-05: what protects the flow when things break. The failure test is only worth something if it fails without the fix, so the first test
/// removes the fix (a provider that ignores the idempotency key) and shows the same crash double charges. Then the dead-letter queue with replay, and the
/// resilient HTTP call.
/// UC-64 y UC-65, NFR-05: lo que protege el flujo cuando algo se rompe. La prueba de falla solo vale si falla sin el arreglo, así que el primer test quita el
/// arreglo (un proveedor que ignora la clave de idempotencia) y muestra que la misma caída cobra dos veces. Después, la cola de mensajes muertos con reproceso y
/// la llamada HTTP resiliente.
/// </summary>
public sealed class ReliabilityTests
{
    [Fact]
    public async Task Without_the_idempotency_key_the_same_crash_charges_twice_so_the_failure_test_detects_it()
    {
        using var factory = new ApiFactory { HonorIdempotencyKey = false };
        using var http = factory.CreateClient();
        var s = await factory.SeedPricedAsync(http, 100.00m);
        var created = await ApiFactory.PostAsync<IdOnly>(http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17));
        factory.Billing.Faults.On("billing.after-charge", n =>
        {
            if (n != 1)
            {
                return ValueTask.CompletedTask;
            }

            _ = Task.Run(() => factory.Billing.Consumer.StopAsync(CancellationToken.None));
            throw new SimulatedCrashException("billing.after-charge");
        });

        (await http.PostAsync($"{s.Url}/bookings/{created.Id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var key = (await factory.InDbAsync(s.Tenant, db => db.Bookings.Where(b => b.Id == new BookingId(created.Id)).Select(b => b.PaymentKey).SingleAsync()))!.Value;
        await Until(() => factory.Billing.Faults.Hits("billing.after-charge") >= 1);
        await Task.Delay(200);
        await factory.Billing.Consumer.StartAsync(CancellationToken.None);
        await ApiFactory.WaitForAsync(http, $"{s.Url}/bookings/{created.Id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment");

        (await factory.Billing.ChargeCountAsync(key)).ShouldBe(2); // BR-54 broken: this is the defect the idempotency key prevents / BR-54 roto: este es el defecto que evita la clave de idempotencia
    }

    [Fact]
    public async Task Unknown_types_and_unsupported_versions_go_straight_to_dead_letter()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var tenant = Guid.NewGuid();
        await factory.Broker.SendAsync(Queues.BillingCommands, Envelope("NotAKnownMessage", 1, "{}", tenant), CancellationToken.None);
        await factory.Broker.SendAsync(Queues.BillingCommands, Envelope(nameof(ChargeBookingRequested), 7, "{}", tenant), CancellationToken.None);
        await factory.Broker.SendAsync(Queues.BillingCommands, Envelope(nameof(ChargeBookingRequested), 1, "{ this is not json", tenant), CancellationToken.None);

        await Until(() => factory.Broker.Pending(Queues.BillingCommands) == 0);
        using var billing = factory.Billing.CreateClient();
        billing.DefaultRequestHeaders.Add("X-Faro-Service-Key", ApiFactory.ServiceKeyForTests);
        var dead = await billing.GetFromJsonAsync<JsonElement>($"/admin/dead-letters/{Queues.BillingCommands}");

        dead.GetArrayLength().ShouldBe(3);
        dead.EnumerateArray().Select(d => d.GetProperty("reason").GetString()).ShouldAllBe(r => r == "Poison"); // no retries: they can never succeed / sin reintentos: nunca podrían salir bien
    }

    [Fact]
    public async Task A_message_that_keeps_failing_goes_to_dead_letter_and_replaying_it_completes_the_saga()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedPricedAsync(http, 100.00m);
        var created = await ApiFactory.PostAsync<IdOnly>(http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17));
        factory.Billing.Faults.CrashFirst("billing.before-charge", 5); // the fifth delivery is the last one: then dead-letter / la quinta entrega es la última: luego dead-letter

        (await http.PostAsync($"{s.Url}/bookings/{created.Id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        using var billing = factory.Billing.CreateClient();
        billing.DefaultRequestHeaders.Add("X-Faro-Service-Key", ApiFactory.ServiceKeyForTests);
        await Until(async () => (await billing.GetFromJsonAsync<JsonElement>($"/admin/dead-letters/{Queues.BillingCommands}")).GetArrayLength() == 1);
        var dead = (await billing.GetFromJsonAsync<JsonElement>($"/admin/dead-letters/{Queues.BillingCommands}"))[0];
        dead.GetProperty("reason").GetString().ShouldBe("MaxDeliveryCountExceeded");
        dead.GetProperty("deliveryCount").GetInt32().ShouldBe(5);
        (await http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{created.Id}")).GetProperty("paymentStatus").GetString().ShouldBe("AwaitingPayment");

        factory.Billing.Faults.Clear(); // the cause is fixed; an operator replays / la causa se arregló; un operador reprocesa
        var replay = await billing.PostAsync($"/admin/dead-letters/{Queues.BillingCommands}/replay", null);
        replay.EnsureSuccessStatusCode();
        (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("replayed").GetInt32().ShouldBe(1);
        var booking = await ApiFactory.WaitForAsync(http, $"{s.Url}/bookings/{created.Id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment");

        booking.GetProperty("status").GetString().ShouldBe("Confirmed");
        (await billing.GetFromJsonAsync<JsonElement>($"/admin/dead-letters/{Queues.BillingCommands}")).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Billing_down_gives_a_503_and_after_a_few_failures_the_circuit_opens_and_stops_calling_it()
    {
        using var failing = new FailingHandler();
        using var factory = new ApiFactory { BillingHandler = () => failing };
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        var created = await ApiFactory.PostAsync<IdOnly>(http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17));
        var url = $"{s.Url}/bookings/{created.Id}/invoice";

        // The resilience pipeline measures its waits with the app's TimeProvider, which the tests freeze: let time run (a quarter second per tick) so backoff and breaker times elapse.
        // El pipeline de resiliencia mide sus esperas con el TimeProvider de la app, que los tests congelan: dejar correr el tiempo (un cuarto de segundo por tick) para que pasen los backoffs y los tiempos del breaker.
        using var stop = new CancellationTokenSource();
        var clock = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                factory.Clock.Advance(TimeSpan.FromMilliseconds(250));
                await Task.Delay(5);
            }
        });

        var statuses = new List<HttpStatusCode>();
        var calls = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            var response = await http.GetAsync(url);
            statuses.Add(response.StatusCode);
            calls.Add(failing.Calls);
            if (i == 0)
            {
                response.Headers.RetryAfter.ShouldNotBeNull();
                (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString().ShouldBe("urn:faro:problem:billing-unavailable");
            }
        }

        await stop.CancelAsync();
        await clock;

        statuses.ShouldAllBe(c => c == HttpStatusCode.ServiceUnavailable); // a 503 with a reason, never a 500 / un 503 con motivo, nunca un 500
        calls[0].ShouldBe(3);                                               // one try and two retries / un intento y dos reintentos
        calls[5].ShouldBe(calls[3]);                                        // the circuit is open: the last calls never reached Billing / el circuito está abierto: las últimas llamadas no llegaron a Facturación
    }

    private static MessageEnvelope Envelope(string type, int version, string payload, Guid tenant) =>
        new(Guid.NewGuid(), type, version, tenant, "test", payload, DateTimeOffset.UtcNow);

    private static Task Until(Func<bool> condition) => Until(() => Task.FromResult(condition()));

    private static async Task Until(Func<Task<bool>> condition, int seconds = 60)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException($"Condition not met in {seconds}s.");
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        private int _calls;

        public int Calls => _calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }
    }
}
