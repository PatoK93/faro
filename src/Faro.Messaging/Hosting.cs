using System.Data;
using System.Diagnostics;
using Faro.SharedKernel;
using Azure.Messaging.ServiceBus;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Faro.Messaging;

public sealed class MessagingOptions
{
    public const string Section = "Messaging";

    /// <summary>"ServiceBus" (emulator or cloud), "Sqs" (Amazon SQS: Floci locally or AWS, step 16) or "InMemory" (tests and single-process runs). / "ServiceBus" (emulador o nube), "Sqs" (Amazon SQS: Floci en local o AWS, paso 16) o "InMemory" (tests y corridas en un solo proceso).</summary>
    public string Transport { get; set; } = "ServiceBus";

    public string? ServiceBusConnectionString { get; set; }

    /// <summary>Endpoint of an SQS emulator (e.g. http://floci:4566); empty = real AWS. Credentials come from the standard AWS chain (environment, profile, task role): none live in configuration. / Endpoint de un emulador de SQS; vacío = AWS real. Las credenciales salen de la cadena estándar de AWS: ninguna vive en la configuración.</summary>
    public Uri? SqsServiceUrl { get; set; }

    public string SqsRegion { get; set; } = "us-east-1";

    /// <summary>Prepended to queue names ("faro-" gives faro-billing-commands); must match the infrastructure code. / Se antepone al nombre de las colas; debe coincidir con el código de infraestructura.</summary>
    public string SqsQueuePrefix { get; set; } = "faro-";

    /// <summary>Fully qualified namespace (e.g. sb-faro-dev.servicebus.windows.net). When set, the client signs in with DefaultAzureCredential (managed identity) and no connection string exists (UC-91). / Espacio de nombres completo. Si está, el cliente ingresa con DefaultAzureCredential (identidad administrada) y no existe connection string (UC-91).</summary>
    public string? ServiceBusNamespace { get; set; }

    /// <summary>Milliseconds between looks at the outbox. / Milisegundos entre revisiones del outbox.</summary>
    public int OutboxPollMilliseconds { get; set; } = 500;

    public int MaxDeliveryCount { get; set; } = 5;

    /// <summary>Maps the dead-letter admin endpoints (replay). Off by default; step 10 puts them behind authorization. / Mapea los endpoints de administración de dead-letter (reproceso). Apagado por defecto; el paso 10 los pone detrás de autorización.</summary>
    public bool AdminEndpoints { get; set; }
}

/// <summary>Sends what the transactional outbox holds. At least once: a crash after sending and before marking resends, and the receiving inbox absorbs the copy. / Envía lo que guarda el outbox transaccional. Al menos una vez: una caída tras enviar y antes de marcar reenvía, y el inbox receptor absorbe la copia.</summary>
public sealed partial class OutboxPublisher(IServiceScopeFactory scopes, IMessageTransport transport, IOptions<MessagingOptions> options, TimeProvider clock, ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await PublishPendingAsync(stoppingToken).ConfigureAwait(false) == 0)
                {
                    await Task.Delay(options.Value.OutboxPollMilliseconds, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
#pragma warning disable CA1031 // The loop must survive a broker or database outage and try again. / El ciclo debe sobrevivir a una caída del broker o la base y reintentar.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(logger, ex);
                await Task.Delay(options.Value.OutboxPollMilliseconds, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>One pass over the outbox; returns how many messages were sent. Public so a test can drive it. / Una pasada por el outbox; retorna cuántos mensajes se enviaron. Público para que un test lo maneje.</summary>
    public async Task<int> PublishPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMessagingDb>();
        var batch = await db.Outbox.Where(o => o.PublishedAt == null).OrderBy(o => o.CreatedAt).Take(50).ToListAsync(cancellationToken).ConfigureAwait(false);
        var sent = 0;
        foreach (var message in batch)
        {
            try
            {
                // The producer span continues the trace of the request that enqueued the message; its id travels in the envelope (UC-111).
                // El span productor continúa la traza de la request que encoló el mensaje; su id viaja en el sobre (UC-111).
                ActivityContext.TryParse(message.TraceParent, null, out var parent);
                using var activity = FaroTelemetry.Source.StartActivity("outbox publish " + message.Queue, ActivityKind.Producer, parent);
                activity?.SetTag("messaging.destination.name", message.Queue);
                activity?.SetTag("messaging.message.type", message.Type);
                activity?.SetTag("faro.tenant_id", message.TenantId);
                var envelope = new MessageEnvelope(message.Id, message.Type, message.Version, message.TenantId, message.CorrelationId, message.Payload, message.CreatedAt, activity?.Id ?? message.TraceParent);
                await transport.SendAsync(message.Queue, envelope, cancellationToken).ConfigureAwait(false);
                message.PublishedAt = clock.GetUtcNow();
                FaroTelemetry.MessagesSent.Add(1, new KeyValuePair<string, object?>("queue", message.Queue));
                FaroTelemetry.OutboxLatency.Record((message.PublishedAt.Value - message.CreatedAt).TotalSeconds);
                sent++;
            }
#pragma warning disable CA1031 // One failing message must not block the ones behind it. / Un mensaje que falla no debe bloquear a los de atrás.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                message.Attempts++;
                message.LastError = ex.Message.Length > 900 ? ex.Message[..900] : ex.Message;
                LogSendFailed(logger, message.Id, message.Queue, ex);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return sent;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox pass failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} could not be sent to {Queue}; it stays pending")]
    private static partial void LogSendFailed(ILogger logger, Guid messageId, string queue, Exception ex);
}

/// <summary>Consumes one queue through the idempotent receiver. / Consume una cola a través del receptor idempotente.</summary>
internal sealed partial class QueueConsumerService(string queue, string consumerName, IMessageTransport transport, MessageProcessor processor, IOptions<MessagingOptions> options, ILogger<QueueConsumerService> logger) : IHostedService, IAsyncDisposable
{
    private IAsyncDisposable? _running;

    public string Queue => queue;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _running = await transport.StartConsumerAsync(
            queue,
            async (message, ct) =>
            {
                try
                {
                    await processor.ProcessAsync(consumerName, message, ct).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not (PoisonMessageException or OperationCanceledException))
                {
                    LogFailed(logger, message.Envelope.MessageId, message.Envelope.Type, message.DeliveryCount, ex);
                    throw;
                }
            },
            new ConsumerOptions(options.Value.MaxDeliveryCount),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_running is not null)
        {
            await _running.DisposeAsync().ConfigureAwait(false);
            _running = null;
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync(CancellationToken.None).ConfigureAwait(false);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} ({Type}) failed on delivery {DeliveryCount}; it will be retried or dead-lettered")]
    private static partial void LogFailed(ILogger logger, Guid messageId, string type, int deliveryCount, Exception ex);
}

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the transport, the idempotent receiver and the handler registry. Call <see cref="AddMessageHandler{TMessage, THandler}"/>,
    /// <see cref="AddQueueConsumer"/> and <see cref="AddOutboxPublisher"/> for what this service does.
    /// Registra el transporte, el receptor idempotente y el registro de manejadores. Llamar <see cref="AddMessageHandler{TMessage, THandler}"/>,
    /// <see cref="AddQueueConsumer"/> y <see cref="AddOutboxPublisher"/> para lo que hace este servicio.
    /// </summary>
    public static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<MessagingOptions>().Bind(configuration.GetSection(MessagingOptions.Section));
        services.TryAddSingleton<IMessageTransport>(sp =>
        {
            var o = sp.GetRequiredService<IOptions<MessagingOptions>>().Value;
            if (string.Equals(o.Transport, "InMemory", StringComparison.OrdinalIgnoreCase))
            {
                return new InMemoryTransport(sp.GetRequiredService<TimeProvider>());
            }

            if (string.Equals(o.Transport, "Sqs", StringComparison.OrdinalIgnoreCase))
            {
                var config = new Amazon.SQS.AmazonSQSConfig { AuthenticationRegion = o.SqsRegion };
                if (o.SqsServiceUrl is null)
                {
                    config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(o.SqsRegion);
                }
                else
                {
                    config.ServiceURL = o.SqsServiceUrl.ToString();
                }

                return new SqsTransport(new Amazon.SQS.AmazonSQSClient(config), o.SqsQueuePrefix);
            }

            // Managed identity (UC-91): no connection string exists when the namespace name is set. / Identidad administrada (UC-91): sin connection string cuando se da el espacio de nombres.
            if (!string.IsNullOrWhiteSpace(o.ServiceBusNamespace))
            {
                return new ServiceBusTransport(new ServiceBusClient(o.ServiceBusNamespace, new Azure.Identity.DefaultAzureCredential()));
            }

            return new ServiceBusTransport(new ServiceBusClient(
                o.ServiceBusConnectionString ?? throw new InvalidOperationException("Set Messaging:ServiceBusConnectionString (dotnet user-secrets) or Messaging:ServiceBusNamespace (managed identity).")));
        });
        services.TryAddSingleton<IFaultInjector, NoFaults>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<MessageHandlerRegistry>();
        services.TryAddSingleton<MessageProcessor>();
        return services;
    }

    /// <summary>Registers a handler for a message type; its name on the wire is the type name. / Registra un manejador para un tipo de mensaje; su nombre en el cable es el nombre del tipo.</summary>
    public static IServiceCollection AddMessageHandler<TMessage, THandler>(this IServiceCollection services, int minVersion = 1, int maxVersion = 1, IsolationLevel isolation = IsolationLevel.ReadCommitted)
        where TMessage : notnull
        where THandler : class, IMessageHandler<TMessage>
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<THandler>();
        services.AddSingleton(new HandlerRegistrationEntry(new HandlerRegistration(typeof(TMessage).Name, typeof(TMessage), typeof(THandler), minVersion, maxVersion, isolation)));
        return services;
    }

    public static IServiceCollection AddOutboxPublisher(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<OutboxPublisher>();
        return services.AddHostedService(sp => sp.GetRequiredService<OutboxPublisher>());
    }

    public static IServiceCollection AddQueueConsumer(this IServiceCollection services, string queue, string consumerName) =>
        services.AddSingleton<IHostedService>(sp => ActivatorUtilities.CreateInstance<QueueConsumerService>(sp, queue, consumerName));
}

