using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Faro.Billing.Contracts;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// The same guarantees as <see cref="RealBrokerTests"/> against Amazon SQS emulated by Floci (step 16): redelivery, dead-letter after the maximum, replay, and the payment saga that survives
/// killing the Billing consumer after the charge. Floci is a throwaway free container, created and destroyed by the run (premise 16); no AWS account is involved (TD-35).
/// Las mismas garantías que <see cref="RealBrokerTests"/> contra Amazon SQS emulado por Floci (paso 16): reentrega, dead-letter tras el máximo, reproceso y la saga de pago que sobrevive
/// a matar al consumidor de Facturación tras el cobro. Floci es un contenedor descartable y gratis, creado y destruido por la corrida (premisa 16); no hay cuenta de AWS (TD-35).
/// </summary>
public sealed class SqsBrokerTests : IAsyncLifetime
{
    private IContainer? _floci;
    private string _url = "";
    private string _prefix = "";

    public async ValueTask InitializeAsync()
    {
        // Opt-in like the Service Bus one. FARO_TEST_SQS points to a running Floci (deploy/aws-local); FARO_TEST_REAL_BROKER=1 starts its own.
        // Opt-in como el de Service Bus. FARO_TEST_SQS apunta a un Floci corriendo (deploy/aws-local); FARO_TEST_REAL_BROKER=1 levanta el suyo.
        if (Environment.GetEnvironmentVariable("FARO_TEST_SQS") is { Length: > 0 } external)
        {
            _url = external;
        }
        else if (Environment.GetEnvironmentVariable("FARO_TEST_REAL_BROKER") == "1")
        {
            _floci = new ContainerBuilder("floci/floci:2.7.0")
                .WithPortBinding(4566, true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(4566).ForPath("/_floci/health")))
                .Build();
            await _floci.StartAsync();
            _url = $"http://{_floci.Hostname}:{_floci.GetMappedPublicPort(4566)}";
        }
        else
        {
            Assert.Skip("Set FARO_TEST_REAL_BROKER=1 (own Floci container) or FARO_TEST_SQS=http://localhost:4566 (running Floci) to run against emulated SQS.");
        }

        // A prefix per run: every test run gets its own queues, so runs never see each other's messages. / Un prefijo por corrida: cada corrida tiene sus colas.
        _prefix = "t" + Guid.NewGuid().ToString("N")[..8] + "-";
        using var admin = NewClient();
        foreach (var queue in new[] { Queues.BillingCommands, Queues.BookingReplies })
        {
            var name = SqsTransport.QueueName(_prefix, queue);
            await admin.CreateQueueAsync(name + SqsTransport.DeadLetterSuffix);
            await admin.CreateQueueAsync(name);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_floci is not null)
        {
            await _floci.DisposeAsync();
        }
    }

    [Fact]
    public async Task SQS_redelivers_a_failed_message_dead_letters_it_after_the_maximum_and_replays_it()
    {
        await using var transport = NewTransport();
        var attempts = new ConcurrentDictionary<Guid, int>();
        var done = new ConcurrentBag<Guid>();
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

        attempts[flaky.MessageId].ShouldBe(3); // failed twice, redelivered, third time worked / falló dos veces, se reentregó, a la tercera salió
        await Until(async () => (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Any(d => d.Envelope.MessageId == broken.MessageId));
        var dead = (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Single(d => d.Envelope.MessageId == broken.MessageId);
        dead.Reason.ShouldBe("MaxDeliveryCountExceeded");
        dead.DeliveryCount.ShouldBe(3);
        // Peeking does not consume: the message is still there for the replay. / Mirar no consume: el mensaje sigue ahí para el reproceso.
        (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Count(d => d.Envelope.MessageId == broken.MessageId).ShouldBe(1);

        fixedNow = true;
        (await transport.ReplayDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).ShouldBe(1);
        await Until(() => done.Contains(broken.MessageId));
        (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SQS_sends_a_poison_message_straight_to_dead_letter_without_retries()
    {
        await using var transport = NewTransport();
        var calls = 0;
        var poison = Envelope();
        await using var consumer = await transport.StartConsumerAsync(Queues.BillingCommands, (_, _) =>
        {
            Interlocked.Increment(ref calls);
            throw new PoisonMessageException("unknown type");
        }, new ConsumerOptions(MaxDeliveryCount: 5), CancellationToken.None);

        await transport.SendAsync(Queues.BillingCommands, poison, CancellationToken.None);
        await Until(async () => (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Any(d => d.Envelope.MessageId == poison.MessageId));

        calls.ShouldBe(1);
        (await transport.PeekDeadLettersAsync(Queues.BillingCommands, 10, CancellationToken.None)).Single(d => d.Envelope.MessageId == poison.MessageId).Reason.ShouldBe("Poison");
    }

    [Fact]
    public async Task The_payment_saga_over_SQS_survives_killing_the_Billing_consumer_after_the_charge()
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
        // The unfinished message comes back when its 30 s visibility timeout ends: that is the "lock expiry" of SQS. / El mensaje sin terminar vuelve al vencer su visibilidad de 30 s.
        var booking = await ApiFactory.WaitForAsync(http, $"{s.Url}/bookings/{created.Id}", b => b.GetProperty("paymentStatus").GetString() != "AwaitingPayment", seconds: 90);

        booking.GetProperty("status").GetString().ShouldBe("Confirmed");
        (await factory.Billing.ChargeCountAsync(key)).ShouldBe(1);
        (await factory.Billing.InDbAsync(s.Tenant, db => db.Invoices.CountAsync())).ShouldBe(1);
    }

    // Floci accepts any key; these are throwaway values for the emulator, not credentials of anything. / Floci acepta cualquier clave; valores descartables del emulador.
    private AmazonSQSClient NewClient() => new(new Amazon.Runtime.BasicAWSCredentials("test", "test"), new AmazonSQSConfig { ServiceURL = _url, AuthenticationRegion = "us-east-1" });

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport owns the client and disposes it. / El transporte es dueño del cliente y lo libera.")]
    private SqsTransport NewTransport() => new(NewClient(), _prefix);

    private static MessageEnvelope Envelope() => new(Guid.NewGuid(), "Probe", 1, Guid.NewGuid(), "test", JsonSerializer.Serialize(new { }), DateTimeOffset.UtcNow);

    private static Task Until(Func<bool> condition) => Until(() => Task.FromResult(condition()));

    private static async Task Until(Func<Task<bool>> condition, int seconds = 90)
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
