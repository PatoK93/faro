namespace Faro.Notifications.Domain;

public enum NotificationKind
{
    BookingConfirmed,
    BookingCancelled,
}

/// <summary>
/// Notifications skeleton (v0.8): records that a notice would be sent. Nothing is sent yet; real channels (email, queue) arrive in v0.9.
/// Esqueleto de notificaciones (v0.8): registra que se enviaría un aviso. Todavía no se envía nada; los canales reales (email, cola) llegan en v0.9.
/// </summary>
public sealed class NotificationRecord
{
    private NotificationRecord()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid BookingId { get; private set; }

    public Guid MemberId { get; private set; }

    public NotificationKind Kind { get; private set; }

    public string Message { get; private set; } = "";

    public DateTimeOffset CreatedAt { get; private set; }

    public static NotificationRecord Create(TenantId tenantId, Guid bookingId, Guid memberId, NotificationKind kind, string message, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        BookingId = bookingId,
        MemberId = memberId,
        Kind = kind,
        Message = message,
        CreatedAt = now,
    };
}
