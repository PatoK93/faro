using Faro.Mediation;

namespace Faro.Tenants.Application;

/// <summary>
/// Published when a space changes or is deactivated, so whoever caches data derived from it (availability) can drop it. Tenants does not
/// know who listens.
/// Se publica al cambiar o dar de baja un espacio, para que quien cachee datos derivados (disponibilidad) los descarte. Tenants no
/// sabe quién escucha.
/// </summary>
public sealed record SpaceChanged(Guid TenantId, Guid SpaceId) : INotification;

/// <summary>
/// Published when a space enters (<paramref name="Started"/> true) or leaves maintenance (BR-07). Bookings reacts by marking or clearing the relocation of its live bookings.
/// Se publica cuando un espacio entra (<paramref name="Started"/> true) o sale de mantenimiento (BR-07). Reservas reacciona marcando o limpiando la reubicación de sus reservas vivas.
/// </summary>
public sealed record SpaceMaintenanceChanged(Guid TenantId, Guid SpaceId, bool Started) : INotification;
