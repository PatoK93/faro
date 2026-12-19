using Faro.Bookings.Contracts;
using Faro.Mediation;

namespace Faro.Bookings.Application;

/// <summary>
/// Turns the events a booking raised into the integration events of the module's contract and publishes them, once the data is saved (ADR-005, ADR-035).
/// Convierte los eventos que levantó una reserva en los eventos de integración del contrato del módulo y los publica, ya guardados los datos (ADR-005, ADR-035).
/// </summary>
public static class DomainEventDispatcher
{
    public static async Task DispatchAsync(Booking booking, IPublisher events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(events);
        var raised = booking.DomainEvents.ToList();
        booking.ClearDomainEvents();
        foreach (var raisedEvent in raised)
        {
            INotification? integration = raisedEvent switch
            {
                BookingWasConfirmed e => new BookingConfirmed(e.TenantId.Value, e.BookingId.Value, e.MemberId.Value, e.Total, e.Currency),
                BookingWasCancelled e => new BookingCancelled(e.TenantId.Value, e.BookingId.Value, e.MemberId.Value, e.Reason, e.RefundAmount),
                _ => null, // an event with no listener outside the module / un evento sin oyentes fuera del módulo
            };
            if (integration is not null)
            {
                await events.Publish(integration, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
