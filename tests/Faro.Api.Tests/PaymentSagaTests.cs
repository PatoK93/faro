using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Faro.Billing.Contracts;
using Faro.Billing.Domain;
using Faro.Billing.Service.Data;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-60 to UC-62 and NFR-05: the payment saga end to end over two services, two databases and one broker. Each test is a way the flow can go wrong, and
/// each asserts the system converges to a correct state: no double charge, no lost message, no booking confirmed without payment.
/// UC-60 a UC-62 y NFR-05: la saga de pago de punta a punta sobre dos servicios, dos bases y un broker. Cada test es una forma en que el flujo puede salir mal,
/// y cada uno verifica que el sistema converge a un estado correcto: sin doble cobro, sin mensaje perdido, sin reserva confirmada sin pago.
/// </summary>
public sealed class PaymentSagaTests : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public PaymentSagaTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Approved_payment_confirms_the_booking_with_one_charge_one_invoice_and_one_notice()
    {
        var (s, id) = await BookAsync(100.00m);

        var booking = await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var key = await KeyAsync(s, id);

        booking.GetProperty("status").GetString().ShouldBe("Confirmed");
        booking.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        booking.GetProperty("invoiceNumber").GetString().ShouldBe("A-0000001");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync())).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.PaymentAttempts.ToListAsync())).ShouldHaveSingleItem().Outcome.ShouldBe(PaymentOutcome.Approved);
    }

    [Fact]
    public async Task Declined_payment_cancels_the_booking_releases_the_space_and_charges_nothing()
    {
        var (s, id) = await BookAsync(100.13m);

        var booking = await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var key = await KeyAsync(s, id);

        booking.GetProperty("status").GetString().ShouldBe("Cancelled");
        booking.GetProperty("paymentStatus").GetString().ShouldBe("Rejected");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(0);
        var invoice = (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync())).ShouldHaveSingleItem();
        invoice.Status.ShouldBe(InvoiceStatus.Voided);
        invoice.Number.ShouldBeNull(); // BR-51: a payment that failed consumes no number / un pago fallido no consume número
        // The space is free again. / El espacio quedó libre de nuevo.
        (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member2, 17), ApiFactory.Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_lost_response_after_the_provider_charged_is_asked_again_with_the_same_key_and_charges_once()
    {
        var (s, id) = await BookAsync(100.14m);

        var booking = await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var key = await KeyAsync(s, id);

        booking.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1); // BR-54
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.PaymentAttempts.ToListAsync())).ShouldHaveSingleItem().Delivery.ShouldBe(2);
    }

    [Fact]
    public async Task A_provider_that_never_answers_times_out_after_the_attempts_and_the_saga_compensates()
    {
        var (s, id) = await BookAsync(100.15m);

        var booking = await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var key = await KeyAsync(s, id);

        booking.GetProperty("status").GetString().ShouldBe("Cancelled");
        booking.GetProperty("paymentStatus").GetString().ShouldBe("TimedOut");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(0);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.PaymentAttempts.ToListAsync())).ShouldHaveSingleItem().Outcome.ShouldBe(PaymentOutcome.TimedOut);
    }

    /// <summary>
    /// THE failure test of step 9: the Billing consumer dies after the provider charged and before its own transaction commits. The message comes back,
    /// the retry asks the provider with the same key, and the system converges: one charge, one invoice, a confirmed booking.
    /// LA prueba de falla del paso 9: el consumidor de Facturación muere después de que el proveedor cobró y antes de que confirme su propia transacción. El
    /// mensaje vuelve, el reintento le pregunta al proveedor con la misma clave y el sistema converge: un cobro, una factura, una reserva confirmada.
    /// </summary>
    [Fact]
    public async Task Killing_the_Billing_consumer_after_the_charge_converges_to_one_charge_and_a_confirmed_booking()
    {
        var (s, id) = await BookAsync(100.00m);
        KillConsumerOnceAfterTheCharge();

        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var key = await KeyAsync(s, id);
        await Eventually(async () => await _factory.Billing.ChargeCountAsync(key) == 1 && _factory.Billing.Faults.Hits("billing.after-charge") >= 1);

        // While the consumer is dead: the money moved, but Billing's transaction rolled back (no invoice, no inbox mark) and the command is still on the queue.
        // Mientras el consumidor está muerto: el dinero se movió, pero la transacción de Facturación se revirtió (sin factura ni marca de inbox) y el comando sigue en la cola.
        await Task.Delay(200);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);
        _factory.Broker.Pending(Queues.BillingCommands).ShouldBe(1);
        (await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}")).GetProperty("paymentStatus").GetString().ShouldBe("AwaitingPayment");

        await _factory.Billing.Consumer.StartAsync(CancellationToken.None); // the process comes back / el proceso vuelve
        var booking = await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment");

        booking.GetProperty("status").GetString().ShouldBe("Confirmed");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync())).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Paid);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.PaymentAttempts.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Duplicate_commands_are_absorbed_by_the_inbox_and_by_the_invoice_state()
    {
        var (s, id) = await BookAsync(100.00m);
        await ApiFactory.ConfirmAsync(_http, s.Url, id);
        var key = await KeyAsync(s, id);

        var command = new ChargeBookingRequested(s.Tenant, id, s.Member, 100.00m, 0m, 100.00m, "Ars", key);
        var sameMessage = Envelope(command, Guid.NewGuid(), s.Tenant);
        await _factory.Broker.SendAsync(Queues.BillingCommands, sameMessage, CancellationToken.None);
        await _factory.Broker.SendAsync(Queues.BillingCommands, sameMessage, CancellationToken.None);                                   // same MessageId: the inbox / mismo MessageId: el inbox
        await _factory.Broker.SendAsync(Queues.BillingCommands, Envelope(command, Guid.NewGuid(), s.Tenant), CancellationToken.None); // new MessageId: the invoice state / otro MessageId: el estado de la factura
        await Eventually(() => Task.FromResult(_factory.Broker.Pending(Queues.BillingCommands) == 0 && _factory.Broker.Pending(Queues.BookingReplies) == 0));
        await Task.Delay(200);

        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(1);
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.PaymentAttempts.CountAsync())).ShouldBe(1);
        var booking = await _http.GetFromJsonAsync<JsonElement>($"{s.Url}/bookings/{id}");
        booking.GetProperty("status").GetString().ShouldBe("Confirmed"); // the repeated approvals did not refund / las aprobaciones repetidas no reembolsaron
        booking.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
    }

    [Fact]
    public async Task Late_approval_after_the_booking_was_cancelled_gives_the_money_back()
    {
        var (s, id) = await BookAsync(100.00m);
        await _factory.Billing.Consumer.StopAsync(CancellationToken.None); // Billing is down: the command waits / Facturación está caída: el comando espera
        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _factory.CreateMemberClient(s.Member).PostAsJsonAsync($"{s.Url}/bookings/{id}/cancel", new { reason = "Changed plans" }, ApiFactory.Json)).EnsureSuccessStatusCode();
        var key = await KeyAsync(s, id);

        await _factory.Billing.Consumer.StartAsync(CancellationToken.None); // it charges a booking that no longer exists as such / cobra una reserva que ya no existe como tal
        var booking = await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("paymentStatus").GetString() == "Refunded");

        booking.GetProperty("status").GetString().ShouldBe("Cancelled");
        (await _factory.Billing.RefundedAsync(key)).ShouldBeTrue();
        (await _factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.ToListAsync())).ShouldHaveSingleItem().Status.ShouldBe(InvoiceStatus.Refunded);
    }

    [Fact]
    public async Task With_the_broker_down_the_confirmation_is_accepted_and_the_message_goes_out_when_it_comes_back()
    {
        var (s, id) = await BookAsync(100.00m);
        _factory.Broker.Down = true;

        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var key = await KeyAsync(s, id);
        await Task.Delay(300);
        var pending = await _factory.InDbAsync(s.Tenant, db => db.Outbox.Where(o => o.PublishedAt == null).ToListAsync());
        pending.ShouldHaveSingleItem().Type.ShouldBe(nameof(ChargeBookingRequested)); // not lost: it waits in the outbox / no se perdió: espera en el outbox

        _factory.Broker.Down = false;
        var booking = await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment");

        booking.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
    }

    [Fact]
    public async Task A_confirmation_that_breaks_a_rule_sends_no_message()
    {
        var s = await _factory.SeedAsync(_http);

        (await _http.PostAsync($"{s.Url}/bookings/{Guid.NewGuid()}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await _factory.InDbAsync(s.Tenant, db => db.Outbox.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Confirming_twice_asks_Billing_once()
    {
        var (s, id) = await BookAsync(100.00m);
        await _factory.Billing.Consumer.StopAsync(CancellationToken.None);

        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await _http.PostAsync($"{s.Url}/bookings/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var key = await KeyAsync(s, id);

        (await _factory.InDbAsync(s.Tenant, db => db.Outbox.CountAsync())).ShouldBe(1);
        await _factory.Billing.Consumer.StartAsync(CancellationToken.None);
        await ApiFactory.WaitForAsync(_http, $"{s.Url}/bookings/{id}", b => b.GetProperty("paymentStatus").GetString() == "Paid");
        (await _factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
    }

    private void KillConsumerOnceAfterTheCharge() => _factory.Billing.Faults.On("billing.after-charge", n =>
    {
        if (n != 1)
        {
            return ValueTask.CompletedTask;
        }

        _ = Task.Run(() => _factory.Billing.Consumer.StopAsync(CancellationToken.None)); // the process dies / el proceso muere
        throw new SimulatedCrashException("billing.after-charge");
    });

    private async Task<(Seed S, Guid Id)> BookAsync(decimal rate)
    {
        var s = await _factory.SeedPricedAsync(_http, rate);
        var created = await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17), ApiFactory.Json);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("price").GetProperty("total").GetDecimal().ShouldBe(rate);
        var id = body.GetProperty("id").GetGuid();
        return (s, id);
    }

    /// <summary>The idempotency key of the charge, fixed on the booking when payment is requested (BR-54). / La clave de idempotencia del cobro, fijada en la reserva al pedir el pago (BR-54).</summary>
    private async Task<Guid> KeyAsync(Seed s, Guid id) =>
        (await _factory.InDbAsync(s.Tenant, db => db.Bookings.Where(b => b.Id == new BookingId(id)).Select(b => b.PaymentKey).SingleAsync()))!.Value;

    private static MessageEnvelope Envelope<T>(T message, Guid messageId, Guid tenant) where T : notnull =>
        new(messageId, typeof(T).Name, 1, tenant, "test", JsonSerializer.Serialize(message, Web), DateTimeOffset.UtcNow);

    private static async Task Eventually(Func<Task<bool>> condition, int seconds = 60)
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
}
