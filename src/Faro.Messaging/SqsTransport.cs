using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using Faro.SharedKernel;

namespace Faro.Messaging;

/// <summary>
/// Amazon SQS transport (Floci locally, AWS later: step 16). Same guarantees as the Service Bus one: at least once, a message is deleted only after the handler returns,
/// a failure gives it back, and after the maximum deliveries (or at once for a poison message) it goes to the queue "-dlq" with its reason. SQS has no peek or sub-queue,
/// so the dead-letter queue is a second queue and the transport moves messages to it itself (send first, delete after: a crash in between duplicates, never loses).
/// Transporte de Amazon SQS (Floci en local, AWS después: paso 16). Mismas garantías que el de Service Bus: al menos una vez, el mensaje se borra solo cuando el manejador
/// retorna, una falla lo devuelve y, tras el máximo de entregas (o de inmediato si es veneno), va a la cola «-dlq» con su motivo. SQS no tiene peek ni subcola: la cola de
/// mensajes muertos es una segunda cola y el transporte mueve los mensajes él mismo (enviar primero, borrar después: una caída en medio duplica, nunca pierde).
/// </summary>
/// <param name="client">The SQS client; the transport owns it. / El cliente de SQS; el transporte es su dueño.</param>
/// <param name="queuePrefix">Prepended to every queue name (e.g. "faro-"); dots become hyphens because SQS names do not allow dots. / Se antepone a cada nombre de cola; los puntos pasan a guiones porque SQS no los permite.</param>
public sealed class SqsTransport(IAmazonSQS client, string queuePrefix = "faro-") : IMessageTransport, IAsyncDisposable
{
    public const string DeadLetterSuffix = "-dlq";

    private const int VisibilitySeconds = 30;
    private const int LongPollSeconds = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ConcurrentDictionary<string, string> _urls = new();

    /// <summary>The SQS queue name for a Faro queue name: prefix, dots to hyphens. / El nombre SQS de una cola de Faro: prefijo y puntos a guiones.</summary>
    public static string QueueName(string prefix, string queue)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(queue);
        return prefix + queue.Replace('.', '-');
    }

    public async Task SendAsync(string queue, MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var url = await UrlAsync(queue, false, cancellationToken).ConfigureAwait(false);
        await client.SendMessageAsync(ToRequest(url, envelope), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IAsyncDisposable> StartConsumerAsync(string queue, MessageHandler handler, ConsumerOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(options);
        var url = await UrlAsync(queue, false, cancellationToken).ConfigureAwait(false);
        var deadUrl = await UrlAsync(queue, true, cancellationToken).ConfigureAwait(false);
        var stop = new CancellationTokenSource();
        var workers = Enumerable.Range(0, Math.Max(1, options.MaxConcurrentCalls))
            .Select(_ => Task.Run(() => PollAsync(queue, url, deadUrl, handler, options, stop.Token), CancellationToken.None))
            .ToArray();
        return new StopOnDispose(stop, workers);
    }

    public async Task<IReadOnlyList<DeadLetter>> PeekDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        var deadUrl = await UrlAsync(queue, true, cancellationToken).ConfigureAwait(false);
        var seen = new List<Message>();
        // SQS cannot peek: receive with a long enough invisibility, read, then hand every message back with visibility 0. / SQS no puede hacer peek: recibir con invisibilidad larga, leer y devolver todo con visibilidad 0.
        while (seen.Count < max)
        {
            var batch = await ReceiveAsync(deadUrl, Math.Min(10, max - seen.Count), VisibilitySeconds, 1, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            seen.AddRange(batch);
        }

        foreach (var m in seen)
        {
            await client.ChangeMessageVisibilityAsync(deadUrl, m.ReceiptHandle, 0, cancellationToken).ConfigureAwait(false);
        }

        return [.. seen.Select(m => new DeadLetter(
            Deserialize(m.Body),
            Attribute(m, "Reason") ?? "",
            Attribute(m, "Description"),
            int.TryParse(Attribute(m, "DeliveryCount"), CultureInfo.InvariantCulture, out var n) ? n : 0))];
    }

    public async Task<int> ReplayDeadLettersAsync(string queue, int max, CancellationToken cancellationToken)
    {
        var url = await UrlAsync(queue, false, cancellationToken).ConfigureAwait(false);
        var deadUrl = await UrlAsync(queue, true, cancellationToken).ConfigureAwait(false);
        var moved = 0;
        while (moved < max)
        {
            var batch = await ReceiveAsync(deadUrl, Math.Min(10, max - moved), VisibilitySeconds, 1, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var m in batch)
            {
                // Send first, delete after: a crash in between duplicates (the inbox absorbs it) and never loses. / Enviar primero, borrar después: una caída en medio duplica (el inbox lo absorbe) y nunca pierde.
                await client.SendMessageAsync(ToRequest(url, Deserialize(m.Body)), cancellationToken).ConfigureAwait(false);
                await client.DeleteMessageAsync(deadUrl, m.ReceiptHandle, cancellationToken).ConfigureAwait(false);
                moved++;
            }
        }

        return moved;
    }

    public ValueTask DisposeAsync()
    {
        client.Dispose();
        return ValueTask.CompletedTask;
    }

    private static SendMessageRequest ToRequest(string url, MessageEnvelope envelope) => new()
    {
        QueueUrl = url,
        MessageBody = JsonSerializer.Serialize(envelope, Json),
        MessageAttributes = new Dictionary<string, MessageAttributeValue>
        {
            ["Type"] = new() { DataType = "String", StringValue = envelope.Type },
            ["MessageId"] = new() { DataType = "String", StringValue = envelope.MessageId.ToString() },
            ["CorrelationId"] = new() { DataType = "String", StringValue = string.IsNullOrEmpty(envelope.CorrelationId) ? "-" : envelope.CorrelationId },
        },
    };

    private static MessageEnvelope Deserialize(string body) => JsonSerializer.Deserialize<MessageEnvelope>(body, Json) ?? throw new JsonException("Empty envelope.");

    private static string? Attribute(Message m, string name) => m.MessageAttributes.TryGetValue(name, out var v) ? v.StringValue : null;

    private async Task<string> UrlAsync(string queue, bool deadLetter, CancellationToken cancellationToken)
    {
        var name = QueueName(queuePrefix, queue) + (deadLetter ? DeadLetterSuffix : "");
        if (_urls.TryGetValue(name, out var cached))
        {
            return cached;
        }

        // Not cached on failure: a queue that does not exist yet may appear (the infrastructure code runs first or later). / Sin caché si falla: una cola que aún no existe puede aparecer.
        var response = await client.GetQueueUrlAsync(name, cancellationToken).ConfigureAwait(false);
        _urls[name] = response.QueueUrl;
        return response.QueueUrl;
    }

    private async Task<List<Message>> ReceiveAsync(string url, int count, int visibilitySeconds, int waitSeconds, CancellationToken cancellationToken)
    {
        var response = await client.ReceiveMessageAsync(new ReceiveMessageRequest
        {
            QueueUrl = url,
            MaxNumberOfMessages = count,
            VisibilityTimeout = visibilitySeconds,
            WaitTimeSeconds = waitSeconds,
            MessageSystemAttributeNames = ["ApproximateReceiveCount"],
            MessageAttributeNames = ["All"],
        }, cancellationToken).ConfigureAwait(false);
        return response.Messages ?? [];
    }

    private async Task PollAsync(string queue, string url, string deadUrl, MessageHandler handler, ConsumerOptions options, CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                foreach (var m in await ReceiveAsync(url, 1, VisibilitySeconds, LongPollSeconds, stopping).ConfigureAwait(false))
                {
                    await HandleAsync(queue, url, deadUrl, m, handler, options, stopping).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is AmazonClientException or HttpRequestException or IOException)
            {
                // A broker outage must not kill the consumer: wait and look again. / Una caída del broker no debe matar al consumidor: esperar y volver a mirar.
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stopping).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task HandleAsync(string queue, string url, string deadUrl, Message m, MessageHandler handler, ConsumerOptions options, CancellationToken stopping)
    {
        var deliveries = m.Attributes.TryGetValue("ApproximateReceiveCount", out var c) && int.TryParse(c, CultureInfo.InvariantCulture, out var n) ? n : 1;
        MessageEnvelope envelope;
        try
        {
            envelope = Deserialize(m.Body);
        }
        catch (JsonException ex)
        {
            await DeadLetterAsync(queue, url, deadUrl, m, "Unreadable", ex.Message, deliveries, stopping).ConfigureAwait(false);
            return;
        }

        try
        {
            await handler(new ReceivedMessage(envelope, deliveries), stopping).ConfigureAwait(false);
            await client.DeleteMessageAsync(url, m.ReceiptHandle, stopping).ConfigureAwait(false);
        }
        catch (PoisonMessageException ex)
        {
            await DeadLetterAsync(queue, url, deadUrl, m, "Poison", ex.Message, deliveries, stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // Stopping: leave the message invisible; it comes back when the visibility timeout ends. / Deteniéndose: dejar el mensaje invisible; vuelve cuando vence el tiempo de visibilidad.
            throw;
        }
#pragma warning disable CA1031 // Any handler failure means "try again or dead-letter". / Cualquier falla del manejador significa «reintentar o dead-letter».
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (deliveries >= options.MaxDeliveryCount)
            {
                await DeadLetterAsync(queue, url, deadUrl, m, "MaxDeliveryCountExceeded", ex.Message, deliveries, stopping).ConfigureAwait(false);
            }
            else
            {
                await client.ChangeMessageVisibilityAsync(url, m.ReceiptHandle, 0, stopping).ConfigureAwait(false); // abandon: back at once / abandonar: vuelve ya
            }
        }
    }

    private async Task DeadLetterAsync(string queue, string url, string deadUrl, Message m, string reason, string description, int deliveries, CancellationToken cancellationToken)
    {
        await client.SendMessageAsync(new SendMessageRequest
        {
            QueueUrl = deadUrl,
            MessageBody = m.Body,
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["Reason"] = new() { DataType = "String", StringValue = reason },
                ["Description"] = new() { DataType = "String", StringValue = description.Length > 900 ? description[..900] : (description.Length == 0 ? "-" : description) },
                ["DeliveryCount"] = new() { DataType = "String", StringValue = deliveries.ToString(CultureInfo.InvariantCulture) },
            },
        }, cancellationToken).ConfigureAwait(false);
        await client.DeleteMessageAsync(url, m.ReceiptHandle, cancellationToken).ConfigureAwait(false);
        FaroTelemetry.DeadLettered.Add(1, new KeyValuePair<string, object?>("queue", queue));
    }

    private sealed class StopOnDispose(CancellationTokenSource stop, Task[] workers) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            // Shutdown must not hang: cancel the long polls and wait a few seconds; what is unfinished is redelivered (at least once). / El apagado no debe colgarse: cancelar y esperar unos segundos; lo no terminado se reentrega.
            await stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException or AmazonClientException)
            {
                // fall through / seguir
            }

            stop.Dispose();
        }
    }
}
