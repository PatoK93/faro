using Faro.Mediation;

namespace Faro.Bookings.Application;

/// <summary>
/// Reacts to a space change published by Tenants: availability derived from it is stale. Bookings listens, Tenants never calls Bookings.
/// Reacciona a un cambio de espacio publicado por Tenants: la disponibilidad derivada quedó vieja. Reservas escucha, Tenants nunca llama a Reservas.
/// </summary>
public sealed class InvalidateAvailabilityOnSpaceChange(IAvailabilityCache cache) : INotificationHandler<SpaceChanged>
{
    public async Task Handle(SpaceChanged notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        await cache.InvalidateSpaceAsync(notification.TenantId, notification.SpaceId, cancellationToken).ConfigureAwait(false);
    }
}
