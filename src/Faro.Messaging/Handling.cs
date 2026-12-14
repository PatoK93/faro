using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Faro.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Faro.Messaging;

/// <summary>What a handler knows about the message it receives. / Lo que un manejador sabe del mensaje que recibe.</summary>
public sealed record MessageContext(MessageEnvelope Envelope, int DeliveryCount, string Consumer);

/// <summary>Handles one message type. Runs inside the inbox transaction: if it throws, nothing it saved stays and the message is retried. / Maneja un tipo de mensaje. Corre dentro de la transacción del inbox: si lanza excepción no queda nada de lo que guardó y el mensaje se reintenta.</summary>
public interface IMessageHandler<in TMessage>
{
    Task HandleAsync(TMessage message, MessageContext context, CancellationToken cancellationToken);
}

/// <summary>Test seam: a named point in a handler where a test can make the process "die". / Punto de prueba: un lugar con nombre en un manejador donde un test puede «matar» el proceso.</summary>
public interface IFaultInjector
{
    ValueTask AtAsync(string point, CancellationToken cancellationToken);
}

internal sealed class NoFaults : IFaultInjector
{
    public ValueTask AtAsync(string point, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

internal sealed record HandlerRegistrationEntry(HandlerRegistration Registration);

internal sealed record HandlerRegistration(string Type, Type MessageType, Type HandlerType, int MinVersion, int MaxVersion, IsolationLevel Isolation);

/// <summary>Finds the handler of a message type and version. / Encuentra el manejador de un tipo y versión de mensaje.</summary>
internal sealed class MessageHandlerRegistry(IEnumerable<HandlerRegistrationEntry> entries)
{
    private readonly Dictionary<string, HandlerRegistration> _byType = entries.ToDictionary(e => e.Registration.Type, e => e.Registration, StringComparer.Ordinal);

    public HandlerRegistration? Find(string type) => _byType.GetValueOrDefault(type);
}

/// <summary>
/// The idempotent receiver: for each message, inside one database transaction it checks the inbox, runs the handler and records the message as
/// processed. A redelivered message that already committed is acknowledged without running again (consumer idempotency).
/// El receptor idempotente: por cada mensaje, dentro de una transacción de base de datos, consulta el inbox, corre el manejador y registra el mensaje como
/// procesado. Un mensaje reentregado que ya confirmó se reconoce sin volver a correr (idempotencia del consumidor).
/// </summary>
internal sealed partial class MessageProcessor(IServiceScopeFactory scopes, MessageHandlerRegistry registry, TimeProvider clock, ILogger<MessageProcessor> logger)
{
    public async Task ProcessAsync(string consumer, ReceivedMessage received, CancellationToken cancellationToken)
    {
        var envelope = received.Envelope;
        var registration = registry.Find(envelope.Type) ?? throw new PoisonMessageException($"No handler for message type '{envelope.Type}'.");
        if (envelope.Version < registration.MinVersion || envelope.Version > registration.MaxVersion)
        {
            throw new PoisonMessageException($"Message {envelope.Type} version {envelope.Version} is not supported (handler reads {registration.MinVersion} to {registration.MaxVersion}).");
        }

        object payload;
        try
        {
            payload = JsonSerializer.Deserialize(envelope.Payload, registration.MessageType, Outbox.JsonOptions) ?? throw new JsonException("Null payload.");
        }
        catch (JsonException ex)
        {
            throw new PoisonMessageException($"Payload of {envelope.Type} is not readable: {ex.Message}", ex);
        }

        ActivityContext.TryParse(envelope.TraceParent, null, out var parent);
        using var activity = FaroTelemetry.Source.StartActivity("process " + envelope.Type, ActivityKind.Consumer, parent);
        activity?.SetTag("messaging.message.type", envelope.Type);
        activity?.SetTag("messaging.consumer", consumer);
        activity?.SetTag("messaging.delivery_count", received.DeliveryCount);
        activity?.SetTag("faro.tenant_id", envelope.TenantId);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMessagingDb>();
        if (db is ITenantScope tenantScope)
        {
            tenantScope.UseTenant(envelope.TenantId);
        }

        using var tx = await db.Database.BeginTransactionAsync(registration.Isolation, cancellationToken).ConfigureAwait(false);
        if (await db.Inbox.AnyAsync(i => i.MessageId == envelope.MessageId && i.Consumer == consumer, cancellationToken).ConfigureAwait(false))
        {
            LogDuplicate(logger, envelope.MessageId, envelope.Type, consumer);
            Count(consumer, "duplicate");
            return;
        }

        db.Inbox.Add(new InboxMessage { MessageId = envelope.MessageId, Consumer = consumer, ProcessedAt = clock.GetUtcNow() });
        var handler = scope.ServiceProvider.GetRequiredService(registration.HandlerType);
        var context = new MessageContext(envelope, received.DeliveryCount, consumer);
        try
        {
            await ((Task)registration.HandlerType.GetMethod(nameof(IMessageHandler<object>.HandleAsync))!.Invoke(handler, [payload, context, cancellationToken])!).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            Count(consumer, "ok");
        }
        catch (DbUpdateException)
        {
            // Another instance of this consumer may have committed the same message a moment ago: then it is a duplicate, acknowledge it.
            // Otra instancia de este consumidor pudo confirmar el mismo mensaje hace un instante: entonces es un duplicado, reconocerlo.
            if (!await AlreadyCommittedAsync(scopes, consumer, envelope.MessageId, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            LogDuplicate(logger, envelope.MessageId, envelope.Type, consumer);
            Count(consumer, "duplicate");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            Count(consumer, "failed");
            throw;
        }
    }

    private static void Count(string consumer, string outcome) =>
        FaroTelemetry.MessagesProcessed.Add(1, new KeyValuePair<string, object?>("consumer", consumer), new KeyValuePair<string, object?>("outcome", outcome));

    private static async Task<bool> AlreadyCommittedAsync(IServiceScopeFactory scopes, string consumer, Guid messageId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMessagingDb>().Inbox.AnyAsync(i => i.MessageId == messageId && i.Consumer == consumer, ct).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} ({Type}) already processed by {Consumer}: acknowledged without running again")]
    private static partial void LogDuplicate(ILogger logger, Guid messageId, string type, string consumer);
}
