using System.Globalization;
using Faro.Bookings.Contracts;
using Faro.Mediation;

namespace Faro.Notifications.Application;

/// <summary>
/// UC-52: records a notice when a booking is confirmed or cancelled. Reacts to Bookings' public events only.
/// UC-52: registra un aviso cuando una reserva se confirma o se cancela. Reacciona solo a los eventos públicos de Reservas.
/// </summary>
public sealed class RecordNotifications(INotificationsDb db, TimeProvider clock)
    : INotificationHandler<BookingConfirmed>, INotificationHandler<BookingCancelled>
{
    public async Task Handle(BookingConfirmed notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        await RecordAsync(
            notification.TenantId, notification.BookingId, notification.MemberId, NotificationKind.BookingConfirmed,
            $"Booking {notification.BookingId} confirmed ({notification.Total.ToString(CultureInfo.InvariantCulture)} {notification.Currency}).",
            cancellationToken).ConfigureAwait(false);
    }

    public async Task Handle(BookingCancelled notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        await RecordAsync(
            notification.TenantId, notification.BookingId, notification.MemberId, NotificationKind.BookingCancelled,
            $"Booking {notification.BookingId} cancelled ({notification.Reason}); refund {notification.RefundAmount.ToString(CultureInfo.InvariantCulture)}.",
            cancellationToken).ConfigureAwait(false);
    }

    private async Task RecordAsync(Guid tenantId, Guid bookingId, Guid memberId, NotificationKind kind, string message, CancellationToken ct)
    {
        db.UseTenant(tenantId);
        db.Notifications.Add(NotificationRecord.Create(new TenantId(tenantId), bookingId, memberId, kind, message, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
