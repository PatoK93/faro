using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Faro.Billing.Contracts;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Testcontainers.ServiceBus;

namespace Faro.Api.Tests;

/// <summary>
/// The same guarantees against the real Azure Service Bus emulator (a throwaway container, free, created and destroyed by the test run: premise 16). The in-memory
/// broker is fast and deterministic; this proves the Service Bus transport behaves the same: redelivery, dead-letter, replay and the kill-the-consumer scenario.
/// Las mismas garantías contra el emulador real de Azure Service Bus (un contenedor descartable, gratis, creado y destruido por la corrida: premisa 16). El broker en
/// memoria es rápido y determinista; esto prueba que el transporte de Service Bus se comporta igual: reentrega, dead-letter, reproceso y el escenario de matar al consumidor.
/// </summary>
public sealed class RealBrokerTests : IAsyncLifetime
{
    private ServiceBusContainer? _emulator;
    private string _connection = "";

    public async ValueTask InitializeAsync()
    {
        // Opt-in: the emulator takes minutes to start and needs Docker. CI sets FARO_TEST_REAL_BROKER=1; locally FARO_TEST_SERVICEBUS points to a running one.
        // Opt-in: el emulador tarda minutos en arrancar y necesita Docker. CI pone FARO_TEST_REAL_BROKER=1; local, FARO_TEST_SERVICEBUS apunta a uno corriendo.
        if (Environment.GetEnvironmentVariable("FARO_TEST_REAL_BROKER") != "1" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FARO_TEST_SERVICEBUS")))
        {
            Assert.Skip("Set FARO_TEST_REAL_BROKER=1 (own container) or FARO_TEST_SERVICEBUS=<connection string> to run against the Service Bus emulator.");
        }

        // FARO_TEST_SERVICEBUS: connection string of an emulator already running (tools/servicebus/docker-compose.yml); otherwise the test starts its own container.
        // FARO_TEST_SERVICEBUS: cadena de conexión de un emulador ya corriendo (tools/servicebus/docker-compose.yml); si no, el test levanta su propio contenedor.
        if (Environment.GetEnvironmentVariable("FARO_TEST_SERVICEBUS") is { Length: > 0 } external)
        {
            _connection = external;
            return;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Faro.sln")))
        {
            dir = dir.Parent;
        }

        var config = Path.Combine(dir!.FullName, "tools", "servicebus", "Config.json");
        _emulator = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
            .WithAcceptLicenseAgreement(true)
            .WithConfig(config)
            .Build();
        await _emulator.StartAsync();
        _connection = _emulator.GetConnectionString();
    }

    public async ValueTask DisposeAsync()
    {
        if (_emulator is not null)
        {
            await _emulator.DisposeAsync();
        }
    }

    [Fact]
    public async Task Service_Bus_redelivers_a_failed_message_dead_letters_it_after_the_maximum_and_replays_it()
    {
        await using var transport = NewTransport();
        var attempts = new System.Collections.Concurrent.ConcurrentDictionary<Guid, int>();
        var done = new System.Collections.Concurrent.ConcurrentBag<Guid>();
        var fixedNow = false;
        var flaky = Envelope();
        var broken = Envelope();
        await using var consumer = await transport.StartConsumerAsync(Queues.BillingCommands, (m, _) =>
        {
            var n = attempts.AddOrUpdate(m.Envelope.MessageId, 1, (_, v) => v + 1);
            if (m.Envelope.MessageId == flaky.MessageId && n < 3)
            {
                throw new InvalidOperationException("transient");
            }

            if (m.Envelope.MessageId == broken.MessageId && !fixedNow)
            {
                throw new InvalidOperationException("still broken");
            }

            done.Add(m.Envelope.MessageId);
            return Task.CompletedTask;
        }, new ConsumerOptions(MaxDeliveryCount: 3), CancellationToken.None);

        await transport.SendAsync(Queues.BillingCommands, flaky, CancellationToken.None);
        await transport.SendAsync(Queues.BillingCommands, broken, CancellationToken.None);
        await Until(() => done.Contains(flaky.MessageId) && attempts.GetValueOrDefault(broken.MessageId) >= 3);

        attempts[flaky.MessageId].ShouldBe(3);  // failed twice, redelivered, third time worked / falló dos veces, se reentregó, a la tercera salió
        await Until(async () => (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Any(d => d.Envelope.MessageId == broken.MessageId));
        var dead = (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Single(d => d.Envelope.MessageId == broken.MessageId);
        dead.Reason.ShouldBe("MaxDeliveryCountExceeded");

        fixedNow = true;
        (await transport.ReplayDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).ShouldBe(1);
        await Until(() => done.Contains(broken.MessageId));
        (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_payment_saga_over_Service_Bus_survives_killing_the_Billing_consumer_after_the_charge()
    {
        await using var transport = NewTransport();
        using var factory = new ApiFactory { RealTransport = transport };
        using var http = factory.CreateClient();
        var s = await factory.SeedPricedAsync(http, 100.00m);
        var created = await ApiFactory.PostAsync<IdOnly>(http, $"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 17));
        factory.Billing.Faults.On("billing.after-charge", n =>
        {
            if (n != 1)
            {
                return ValueTask.CompletedTask;
            }

            _ = Task.Run(() => factory.Billing.Consumer.StopAsync(CancellationToken.None)); // the process dies / el proceso muere
            throw new SimulatedCrashException("billing.after-charge");
        });

        (await http.PostAsync($"{s.Url}/bookings/{created.Id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var key = (await factory.InDbAsync(s.Tenant, db => db.Bookings.Where(b => b.Id == new BookingId(created.Id)).Select(b => b.PaymentKey).SingleAsync()))!.Value;
        await Until(async () => await factory.Billing.ChargeCountAsync(key) == 1 && factory.Billing.Faults.Hits("billing.after-charge") >= 1);
        await Task.Delay(500);
        (await factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(0);

        await factory.Billing.Consumer.StartAsync(CancellationToken.None);
        var booking = await ApiFactory.WaitForAsync(http, $"{s.Url}/bookings/{created.Id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment", seconds: 60);

        booking.GetProperty("status").GetString().ShouldBe("Confirmed");
        (await factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
        (await factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(1);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport owns the client and disposes it. / El transporte es dueño del cliente y lo libera.")]
    private ServiceBusTransport NewTransport() => new(new ServiceBusClient(_connection));

    private static MessageEnvelope Envelope() => new(Guid.NewGuid(), "Probe", 1, Guid.NewGuid(), "test", JsonSerializer.Serialize(new { }), DateTimeOffset.UtcNow);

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

            await Task.Delay(100);
        }

        throw new TimeoutException($"Condition not met in {seconds}s.");
    }
}
