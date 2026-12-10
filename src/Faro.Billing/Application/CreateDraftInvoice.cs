using Faro.Bookings.Contracts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Faro.Billing.Application;

/// <summary>
/// UC-52: a confirmed booking gets one draft invoice. It sees Bookings only through its public contract (the event) and skips a
/// booking that already has one, so a repeated event never bills twice.
/// UC-52: una reserva confirmada recibe una factura Borrador. Ve Reservas solo por su contrato público (el evento) y saltea una
/// reserva que ya tiene factura, así un evento repetido nunca factura dos veces.
/// </summary>
public sealed class CreateDraftInvoice(IBillingDb db, TimeProvider clock) : INotificationHandler<BookingConfirmed>
{
    public async Task Handle(BookingConfirmed notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        db.UseTenant(notification.TenantId);
        if (await db.Invoices.AnyAsync(i => i.BookingId == notification.BookingId, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var currency = Enum.Parse<Currency>(notification.Currency);
        db.Invoices.Add(Invoice.Draft(new TenantId(notification.TenantId), notification.BookingId, notification.Total, currency, clock.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
