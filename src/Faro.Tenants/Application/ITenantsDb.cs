using Microsoft.EntityFrameworkCore;

namespace Faro.Tenants.Application;

/// <summary>
/// Database port of the Tenants module: only the sets it owns. The host's single DbContext implements it (ADR-003), so the
/// module never sees the other modules' tables.
/// Puerto de base de datos del módulo Tenants: solo los conjuntos que le pertenecen. El único DbContext del anfitrión lo
/// implementa (ADR-003), así el módulo nunca ve las tablas de los otros.
/// </summary>
public interface ITenantsDb : ITenantScope
{
    DbSet<Tenant> Tenants { get; }

    DbSet<Location> Locations { get; }

    DbSet<Space> Spaces { get; }

    DbSet<Member> Members { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
