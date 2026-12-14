using System.Collections.Concurrent;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Faro.SharedKernel;

namespace Faro.Messaging;

/// <summary>
/// Azure Service Bus transport (the local emulator or the cloud). Messages are completed only after the handler returns; a failure abandons the message
/// (it comes back) until the maximum deliveries, then it is dead-lettered with its reason.
/// Transporte de Azure Service Bus (emulador local o nube). Los mensajes se completan solo cuando el manejador retorna; una falla los abandona (vuelven)
/// hasta el máximo de entregas y entonces van a dead-letter con su motivo.
/// </summary>
public sealed class ServiceBusTransport(ServiceBusClient client) : IMessageTransport, IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new();

    public async Task SendAsync(string queue, MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var sender = _senders.GetOrAdd(queue, client.CreateSender);
        await sender.SendMessageAsync(ToMessage(envelope), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IAsyncDisposable> StartConsumerAsync(string queue, MessageHandler handler, ConsumerOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(options);
        var processor = client.CreateProcessor(queue, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            MaxConcurrentCalls = options.MaxConcurrentCalls,
            MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5),
        });
        processor.ProcessMessageAsync += async args =>
        {
            MessageEnvelope envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<MessageEnvelope>(args.Message.Body.ToString(), Json) ?? throw new JsonException("Empty envelope.");
            }
            catch (JsonException ex)
            {
                await args.DeadLetterMessageAsync(args.Message, "Unreadable", ex.Message, args.CancellationToken).ConfigureAwait(false);
                FaroTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("queue", queue));
                return;
            }

            try
            {
                await handler(new ReceivedMessage(envelope, args.Message.DeliveryCount), args.CancellationToken).ConfigureAwait(false);
                await args.CompleteMessageAsync(args.Message, args.CancellationToken).ConfigureAwait(false);
            }
            catch (PoisonMessageException ex)
            {
                await args.DeadLetterMessageAsync(args.Message, "Poison", ex.Message, args.CancellationToken).ConfigureAwait(false);
                FaroTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("queue", queue));
            }
            catch (OperationCanceledException) when (args.CancellationToken.IsCancellationRequested)
            {
                // Stopping: leave the message locked; it comes back when the lock expires or the next consumer asks.
                // Deteniéndose: dejar el mensaje bloqueado; vuelve cuando vence el bloqueo o lo pide el próximo consumidor.
                throw;
            }
#pragma warning disable CA1031 // Any handler failure means "try again or dead-letter". / Cualquier falla del manejador significa «reintentar o dead-letter».
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (args.Message.DeliveryCount >= options.MaxDeliveryCount)
                {
                    await args.DeadLetterMessageAsync(args.Message, "MaxDeliveryCountExceeded", ex.Message, args.CancellationToken).ConfigureAwait(false);
                    FaroTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("queue", queue));
                }
                else
                {
                    await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken).ConfigureAwait(false);
                }
            }
        };
        processor.ProcessErrorAsync += _ => Task.CompletedTask; // Logged by the consumer service; the processor keeps running. / Lo registra el servicio consumidor; el procesador sigue.
        await processor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
        return new StopOnDispose(processor);
    }

    public async Task<IReadOnlyList<DeadLetter>> PeekDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        var receiver = client.CreateReceiver(queue, new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
        await using var disposeReceiver = receiver.ConfigureAwait(false);
        var peeked = await receiver.PeekMessagesAsync(max, cancellationToken: cancellationToken).ConfigureAwait(false);
        return [.. peeked.Select(m => new DeadLetter(
            JsonSerializer.Deserialize<MessageEnvelope>(m.Body.ToString(), Json)!,
            m.DeadLetterReason ?? "",
            m.DeadLetterErrorDescription,
            m.DeliveryCount))];
    }

    public async Task<int> ReplayDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        var receiver = client.CreateReceiver(queue, new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
        await using var disposeReceiver = receiver.ConfigureAwait(false);
        var sender = _senders.GetOrAdd(queue, client.CreateSender);
        var messages = await receiver.ReceiveMessagesAsync(max, TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        foreach (var m in messages)
        {
            // Send first, complete after: a crash in between duplicates (the inbox absorbs it) and never loses. / Enviar primero, completar después: una caída en medio duplica (el inbox lo absorbe) y nunca pierde.
            await sender.SendMessageAsync(ToMessage(JsonSerializer.Deserialize<MessageEnvelope>(m.Body.ToString(), Json)!), cancellationToken).ConfigureAwait(false);
            await receiver.CompleteMessageAsync(m, cancellationToken).ConfigureAwait(false);
        }

        return messages.Count;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var sender in _senders.Values)
        {
            await sender.DisposeAsync().ConfigureAwait(false);
        }

        await client.DisposeAsync().ConfigureAwait(false);
    }

    private static ServiceBusMessage ToMessage(MessageEnvelope envelope) => new(BinaryData.FromString(JsonSerializer.Serialize(envelope, Json)))
    {
        MessageId = envelope.MessageId.ToString(),
        Subject = envelope.Type,
        CorrelationId = envelope.CorrelationId,
        ContentType = "application/json",
    };

    private sealed class StopOnDispose(ServiceBusProcessor processor) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            // Shutdown must not hang on a slow broker: wait a few seconds for the drain, then dispose anyway. Anything unfinished is redelivered (at least once).
            // El apagado no debe colgarse por un broker lento: esperar unos segundos el drenaje y liberar igual. Lo no terminado se reentrega (al menos una vez).
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await processor.StopProcessingAsync(limit.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or TimeoutException or ServiceBusException)
            {
                // fall through to dispose / seguir a liberar
            }

            try
            {
                await processor.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is TimeoutException or ServiceBusException or OperationCanceledException)
            {
                // closing the link drains it too; a slow broker must not fail the shutdown / cerrar el enlace también lo drena; un broker lento no debe romper el apagado
            }
        }
    }
}
