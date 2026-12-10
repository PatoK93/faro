using Microsoft.EntityFrameworkCore;

namespace Faro.Tenants.Application;

/// <summary>
/// Shared lookups of the Tenants module; other modules reuse them through the public port. / Búsquedas compartidas del módulo
/// Tenants; los otros módulos las reutilizan a través del puerto público.
/// </summary>
public static class TenantQueries
{
    public static async Task EnsureTenantAsync(this ITenantsDb db, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(id);
        if (!await db.Tenants.AnyAsync(t => t.Id == new TenantId(id), ct).ConfigureAwait(false))
        {
            throw NotFoundException.For("Tenant", id);
        }
    }

    // The whole tenant aggregate (catalog) in 5 queries instead of a cartesian product. / El agregado tenant completo (catálogo) en 5 consultas en vez de un producto cartesiano.
    public static async Task<Tenant> FindTenantAsync(this ITenantsDb db, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(id);
        return await db.Tenants
            .Include(t => t.Locations)
            .Include(t => t.Spaces)
            .Include(t => t.Plans)
            .Include(t => t.PromoCodes)
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == new TenantId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Tenant", id);
    }

    public static async Task<Member> FindMemberAsync(this ITenantsDb db, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return await db.Members.FirstOrDefaultAsync(m => m.Id == new MemberId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Member", id);
    }

    public static async Task<Location> FindLocationAsync(this ITenantsDb db, Guid tenantId, Guid locationId, CancellationToken ct)
    {
        await db.EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        return await db.Locations.FirstOrDefaultAsync(l => l.Id == new LocationId(locationId), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Location", locationId);
    }

    public static async Task<Space> FindSpaceAsync(this ITenantsDb db, Guid tenantId, Guid spaceId, CancellationToken ct)
    {
        await db.EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        return await db.Spaces.FirstOrDefaultAsync(s => s.Id == new SpaceId(spaceId), ct).ConfigureAwait(false)
            ?? throw new DomainException(DomainErrorCode.SpaceNotFound, "BR-40", $"Space {spaceId} does not exist in this tenant.");
    }
}
