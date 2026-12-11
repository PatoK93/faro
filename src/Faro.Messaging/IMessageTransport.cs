namespace Faro.Messaging;

public delegate Task MessageHandler(ReceivedMessage message, CancellationToken cancellationToken);

/// <summary>How a consumer behaves: after <see cref="MaxDeliveryCount"/> failed tries the message goes to dead-letter. / Cómo se comporta un consumidor: tras <see cref="MaxDeliveryCount"/> intentos fallidos el mensaje va a dead-letter.</summary>
public sealed record ConsumerOptions(int MaxDeliveryCount = 5, int MaxConcurrentCalls = 4);

/// <summary>
/// A message broker seen from Faro: at-least-once delivery on named queues, a dead-letter queue per queue. Two implementations: Azure Service Bus
/// (emulator locally, the cloud later) and an in-memory one for fast tests.
/// Un broker de mensajes visto desde Faro: entrega al menos una vez en colas con nombre, una cola de mensajes muertos por cola. Dos implementaciones:
/// Azure Service Bus (emulador en local, la nube después) y una en memoria para tests rápidos.
/// </summary>
public interface IMessageTransport
{
    Task SendAsync(string queue, MessageEnvelope envelope, CancellationToken cancellationToken);

    /// <summary>Starts receiving. A handler that returns completes the message; one that throws gives it back (abandon) for another try. Dispose to stop. / Empieza a recibir. Un manejador que retorna completa el mensaje; uno que lanza excepción lo devuelve (abandon) para otro intento. Disponer para detener.</summary>
    Task<IAsyncDisposable> StartConsumerAsync(string queue, MessageHandler handler, ConsumerOptions options, CancellationToken cancellationToken);

    Task<IReadOnlyList<DeadLetter>> PeekDeadLettersAsync(string queue, int max, CancellationToken cancellationToken);

    /// <summary>Moves up to <paramref name="max"/> dead letters back to the main queue; returns how many. / Devuelve hasta <paramref name="max"/> mensajes muertos a la cola principal; retorna cuántos.</summary>
    Task<int> ReplayDeadLettersAsync(string queue, int max, CancellationToken cancellationToken);
}
