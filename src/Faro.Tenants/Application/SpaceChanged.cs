using MediatR;

namespace Faro.Tenants.Application;

/// <summary>
/// Published when a space changes or is deactivated, so whoever caches data derived from it (availability) can drop it. Tenants does not
/// know who listens.
/// Se publica al cambiar o dar de baja un espacio, para que quien cachee datos derivados (disponibilidad) los descarte. Tenants no
/// sabe quién escucha.
/// </summary>
public sealed record SpaceChanged(Guid TenantId, Guid SpaceId) : INotification;
