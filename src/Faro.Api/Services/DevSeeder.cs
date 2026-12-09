using Faro.Api.Data;
using Faro.Domain;
using Microsoft.EntityFrameworkCore;

namespace Faro.Api.Services;

/// <summary>
/// Loads one synthetic tenant with fixed ids, so the front (config) and the end-to-end tests can point at it.
/// Idempotent: it does nothing if the tenant already exists in the database.
/// Carga un tenant sintético con ids fijos, para que el front (config) y las pruebas de punta a punta lo usen.
/// Idempotente: no hace nada si el tenant ya existe en la base.
/// Fictional data only. / Solo datos ficticios.
/// </summary>
internal static class DevSeeder
{
    public static readonly Guid TenantId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    public static readonly Guid MemberId = Guid.Parse("22222222-2222-4222-8222-222222222222");

    public static async Task SeedAsync(FaroDbContext db, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(TenantId);
        if (await db.Tenants.AnyAsync(t => t.Id == new Faro.Domain.TenantId(TenantId), ct).ConfigureAwait(false))
        {
            return;
        }

        var tenant = new Tenant(new TenantId(TenantId), "Nido Cowork", Currency.Ars);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        var days = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var palermo = tenant.AddLocation("Palermo", "Calle Falsa 123", zone, OpeningHours.Uniform(days, new TimeOnly(8, 0), new TimeOnly(20, 0)));
        tenant.AddSpace(palermo.Id, "Room A", SpaceType.MeetingRoom, 6, 5000m, SpaceAttributes.Screen | SpaceAttributes.Whiteboard);
        tenant.AddSpace(palermo.Id, "Room B", SpaceType.MeetingRoom, 10, 8000m, SpaceAttributes.None);
        tenant.AddSpace(palermo.Id, "Booth 1", SpaceType.PhoneBooth, 1, 800m, SpaceAttributes.None);
        tenant.AddSpace(palermo.Id, "Desk 1", SpaceType.FlexDesk, 1, 1200m, SpaceAttributes.None);
        db.Tenants.Add(tenant);
        db.Members.Add(new Member(new MemberId(MemberId), tenant.Id, "Ana Prueba", "ana@example.test"));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
