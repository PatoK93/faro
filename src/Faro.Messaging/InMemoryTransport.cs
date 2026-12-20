namespace Faro.Messaging;

/// <summary>
/// Broker in memory with the same contract as Service Bus: a message is delivered at least once, stays until a handler completes it, goes back after a
/// failure or a consumer stopped mid-handler, and moves to dead-letter after the maximum deliveries. One instance is shared by every host of a test.
/// Broker en memoria con el mismo contrato que Service Bus: un mensaje se entrega al menos una vez, queda hasta que un manejador lo completa, vuelve tras
/// una falla o un consumidor detenido a mitad del manejo, y pasa a dead-letter tras el máximo de entregas. Una instancia se comparte entre los hosts de un test.
/// </summary>
public sealed class InMemoryTransport : IMessageTransport
{
    private static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(20);

    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, List<Entry>> _queues = [];
    private readonly Dictionary<string, List<DeadLetter>> _dead = [];

    /// <summary>Creates the broker; the clock drives retry visibility (default: the system clock). / Crea el broker; el reloj maneja cuándo vuelve a verse un mensaje (por defecto, el del sistema).</summary>
    public InMemoryTransport(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    /// <summary>Messages waiting or in flight in <paramref name="queue"/>. / Mensajes esperando o en proceso en <paramref name="queue"/>.</summary>
    public int Pending(string queue)
    {
        lock (_gate)
        {
            return _queues.TryGetValue(queue, out var q) ? q.Count : 0;
        }
    }

    public Task SendAsync(string queue, MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            QueueOf(queue).Add(new Entry(envelope));
        }

        return Task.CompletedTask;
    }

    public Task<IAsyncDisposable> StartConsumerAsync(string queue, MessageHandler handler, ConsumerOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(options);
        var consumer = new Consumer(this, queue, handler, options);
        return Task.FromResult<IAsyncDisposable>(consumer);
    }

    public Task<IReadOnlyList<DeadLetter>> PeekDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<DeadLetter>>(DeadOf(queue).Take(max).ToList());
        }
    }

    public Task<int> ReplayDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var dead = DeadOf(queue);
            var moved = dead.Take(max).ToList();
            foreach (var d in moved)
            {
                QueueOf(queue).Add(new Entry(d.Envelope));
                dead.Remove(d);
            }

            return Task.FromResult(moved.Count);
        }
    }

    private List<Entry> QueueOf(string queue) => _queues.TryGetValue(queue, out var q) ? q : _queues[queue] = [];

    private List<DeadLetter> DeadOf(string queue) => _dead.TryGetValue(queue, out var d) ? d : _dead[queue] = [];

    private Entry? TakeNext(string queue)
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var next = QueueOf(queue).FirstOrDefault(e => !e.InFlight && e.VisibleAt <= now);
            if (next is null)
            {
                return null;
            }

            next.InFlight = true;
            next.Deliveries++;
            return next;
        }
    }

    private void Complete(string queue, Entry entry)
    {
        lock (_gate)
        {
            QueueOf(queue).Remove(entry);
        }
    }

    private void GiveBack(string queue, Entry entry)
    {
        lock (_gate)
        {
            entry.InFlight = false;
            entry.VisibleAt = _clock.GetUtcNow() + Retry;
        }
    }

    private void Kill(string queue, Entry entry, string reason, string? description)
    {
        lock (_gate)
        {
            QueueOf(queue).Remove(entry);
            DeadOf(queue).Add(new DeadLetter(entry.Envelope, reason, description, entry.Deliveries));
        }
    }

    private sealed class Entry(MessageEnvelope envelope)
    {
        public MessageEnvelope Envelope { get; } = envelope;

        public bool InFlight { get; set; }

        public int Deliveries { get; set; }

        public DateTimeOffset VisibleAt { get; set; }
    }

    private sealed class Consumer : IAsyncDisposable
    {
        private readonly InMemoryTransport _broker;
        private readonly string _queue;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        public Consumer(InMemoryTransport broker, string queue, MessageHandler handler, ConsumerOptions options)
        {
            _broker = broker;
            _queue = queue;
            _loop = Task.Run(() => RunAsync(handler, options));
        }

        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return; // a host may stop the consumer and then dispose it / un host puede detener el consumidor y después liberarlo
            }

            await _stop.CancelAsync().ConfigureAwait(false);
            await _loop.ConfigureAwait(false);
            _stop.Dispose();
        }

        private async Task RunAsync(MessageHandler handler, ConsumerOptions options)
        {
            while (!_stop.IsCancellationRequested)
            {
                var entry = _broker.TakeNext(_queue);
                if (entry is null)
                {
                    try
                    {
                        await Task.Delay(10, _stop.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    continue;
                }

                await DeliverAsync(entry, handler, options).ConfigureAwait(false);
            }
        }

        private async Task DeliverAsync(Entry entry, MessageHandler handler, ConsumerOptions options)
        {
            try
            {
                await handler(new ReceivedMessage(entry.Envelope, entry.Deliveries), _stop.Token).ConfigureAwait(false);
                _broker.Complete(_queue, entry);
            }
            catch (PoisonMessageException ex)
            {
                _broker.Kill(_queue, entry, "Poison", ex.Message);
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // The consumer was killed mid-handler: no ack, the broker keeps the message for the next consumer.
                // El consumidor murió a mitad del manejo: sin ack, el broker conserva el mensaje para el próximo consumidor.
                _broker.GiveBack(_queue, entry);
            }
#pragma warning disable CA1031 // Any handler failure means "try again or dead-letter", like a real broker. / Cualquier falla del manejador significa «reintentar o dead-letter», como un broker real.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (entry.Deliveries >= options.MaxDeliveryCount)
                {
                    _broker.Kill(_queue, entry, "MaxDeliveryCountExceeded", ex.Message);
                }
                else
                {
                    _broker.GiveBack(_queue, entry);
                }
            }
        }
    }
}
