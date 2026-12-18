using Faro.Bookings.Contracts;
using Faro.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Faro.Bookings.Application;

/// <summary>
/// Puts the analytics event of a booking status change in the outbox (UC-191). Call it before the SaveChanges that stores the change: the event is sent only when
/// that commit succeeds, so the change and its event exist together or not at all (NFR-99). It is not part of the payment saga and nothing reads it inside Faro.
/// Deja en el outbox el evento de analytics de un cambio de estado de una reserva (UC-191). Llamarlo antes del SaveChanges que guarda el cambio: el evento sale solo
/// si ese commit se confirma, así el cambio y su evento existen juntos o no existen (NFR-99). No es parte de la saga de pago y nada lo lee dentro de Faro.
/// </summary>
internal static class AnalyticsEvents
{
    public static async Task EnqueueAsync(IBookingsDb db, Booking booking, string status, TimeProvider clock, CancellationToken cancellationToken)
    {
        var space = await db.Spaces.IgnoreQueryFilters().FirstAsync(s => s.Id == booking.SpaceId && s.TenantId == booking.TenantId, cancellationToken).ConfigureAwait(false);
        var location = await db.Locations.IgnoreQueryFilters().FirstAsync(l => l.Id == space.LocationId && l.TenantId == booking.TenantId, cancellationToken).ConfigureAwait(false);
        var price = booking.Price;
        var evt = new BookingStatusChanged(
            booking.TenantId.Value,
            booking.Id.Value,
            booking.MemberId.Value,
            location.Id.Value,
            location.Name,
            space.Id.Value,
            space.Name,
            space.Type.ToString(),
            status,
            booking.Interval.Start,
            booking.Interval.End,
            booking.Attendees,
            price.NetAmount,
            price.VatAmount,
            price.Total,
            price.Currency.ToString(),
            booking.Refund?.Amount ?? 0m,
            clock.GetUtcNow());
        Outbox.Enqueue(db, AnalyticsQueues.Events, evt, booking.TenantId.Value, clock);
    }
}
