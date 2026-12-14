using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Faro.Messaging;

/// <summary>
/// What travels on a queue. The payload is the JSON of one contract record; Type and Version say how to read it (message versioning).
/// Lo que viaja por una cola. El payload es el JSON de un record de contrato; Type y Version dicen cómo leerlo (versionado de mensajes).
/// </summary>
public sealed record MessageEnvelope(Guid MessageId, string Type, int Version, Guid TenantId, string CorrelationId, string Payload, DateTimeOffset SentAt, string? TraceParent = null);

/// <summary>A message handed to a consumer; DeliveryCount is 1 on the first try. / Un mensaje entregado a un consumidor; DeliveryCount es 1 en el primer intento.</summary>
public sealed record ReceivedMessage(MessageEnvelope Envelope, int DeliveryCount);

/// <summary>A message parked in the dead-letter queue and why. / Un mensaje estacionado en la cola de mensajes muertos y por qué.</summary>
public sealed record DeadLetter(MessageEnvelope Envelope, string Reason, string? Description, int DeliveryCount);

/// <summary>The message can never succeed (unknown type, unreadable payload): straight to dead-letter, no retries. / El mensaje nunca va a poder procesarse (tipo desconocido, payload ilegible): directo a dead-letter, sin reintentos.</summary>
public sealed class PoisonMessageException : Exception
{
    public PoisonMessageException()
    {
    }

    public PoisonMessageException(string message)
        : base(message)
    {
    }

    public PoisonMessageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A message to send, stored in the same transaction as the business change (transactional outbox). / Un mensaje por enviar, guardado en la misma transacción que el cambio de negocio (outbox transaccional).</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public string Queue { get; set; } = "";

    public string Type { get; set; } = "";

    public int Version { get; set; }

    public Guid TenantId { get; set; }

    public string CorrelationId { get; set; } = "";

    public string Payload { get; set; } = "";

    /// <summary>W3C traceparent of the span that enqueued the message, so the trace continues across the outbox (UC-111). / traceparent W3C del span que encoló el mensaje, para que la traza siga a través del outbox.</summary>
    public string? TraceParent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}

/// <summary>A message already processed by a consumer: the idempotent receiver (inbox). / Un mensaje ya procesado por un consumidor: el receptor idempotente (inbox).</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; set; }

    public string Consumer { get; set; } = "";

    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>Database port of the messaging tables; every service that sends or receives implements it on its own DbContext. / Puerto de base de datos de las tablas de mensajería; cada servicio que envía o recibe lo implementa en su propio DbContext.</summary>
public interface IMessagingDb
{
    DbSet<OutboxMessage> Outbox { get; }

    DbSet<InboxMessage> Inbox { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public static class MessagingModel
{
    /// <summary>Maps Outbox and Inbox into <paramref name="schema"/>. Neither table is tenant-filtered: they are infrastructure. / Mapea Outbox e Inbox en <paramref name="schema"/>. Ninguna tabla se filtra por tenant: son infraestructura.</summary>
    public static ModelBuilder AddMessaging(this ModelBuilder model, string schema)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.Entity<OutboxMessage>(e =>
        {
            e.ToTable("Outbox", schema);
            e.HasKey(o => o.Id);
            e.Property(o => o.Id).ValueGeneratedNever();
            e.Property(o => o.Queue).HasMaxLength(100);
            e.Property(o => o.Type).HasMaxLength(100);
            e.Property(o => o.CorrelationId).HasMaxLength(100);
            e.Property(o => o.Payload).HasMaxLength(-1);
            e.Property(o => o.LastError).HasMaxLength(1000);
            e.Property(o => o.TraceParent).HasMaxLength(100);
            e.HasIndex(o => new { o.PublishedAt, o.CreatedAt }).HasDatabaseName("IX_Outbox_Pending");
        });
        model.Entity<InboxMessage>(e =>
        {
            e.ToTable("Inbox", schema);
            e.HasKey(i => new { i.MessageId, i.Consumer });
            e.Property(i => i.Consumer).HasMaxLength(100);
        });
        return model;
    }
}

public static class Outbox
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static JsonSerializerOptions JsonOptions => Json;

    /// <summary>
    /// Adds a message to the outbox of the current unit of work. It is sent only after the caller's SaveChanges commits, so the business change
    /// and its message exist together or not at all.
    /// Agrega un mensaje al outbox de la unidad de trabajo actual. Se envía solo cuando el SaveChanges del llamador confirma: el cambio de negocio
    /// y su mensaje existen juntos o no existen.
    /// </summary>
    public static Guid Enqueue<T>(IMessagingDb db, string queue, T message, Guid tenantId, TimeProvider clock, string? correlationId = null, int version = 1)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        var id = Guid.NewGuid();
        db.Outbox.Add(new OutboxMessage
        {
            Id = id,
            Queue = queue,
            Type = typeof(T).Name,
            Version = version,
            TenantId = tenantId,
            CorrelationId = correlationId ?? System.Diagnostics.Activity.Current?.TraceId.ToString() ?? id.ToString("N"),
            Payload = JsonSerializer.Serialize(message, Json),
            TraceParent = System.Diagnostics.Activity.Current?.Id,
            CreatedAt = clock.GetUtcNow(),
        });
        return id;
    }
}
