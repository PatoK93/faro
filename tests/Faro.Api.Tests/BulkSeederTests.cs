using Faro.Api.Services;
using Faro.Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// Step 5B gap (ADR-032, UC-221): the optional Bogus seed loads the same members every run, books them through the real rules and does nothing the second time.
/// Gap del paso 5B (ADR-032, UC-221): la semilla opcional con Bogus carga los mismos miembros en cada corrida, los reserva con las reglas reales y la segunda vez no hace nada.
/// </summary>
public sealed class BulkSeederTests
{
    [Fact]
    public async Task Bulk_seed_loads_confirmed_bookings_once_and_is_idempotent()
    {
        using var factory = new ApiFactory().With("Seed:Enabled", "true").With("Seed:BulkMembers", "40").With("Seed:BulkBookings", "120");
        var (members, bookings, confirmed) = await factory.InDbAsync(DevSeeder.TenantId, async db => (
            await db.Members.CountAsync(),
            await db.Bookings.CountAsync(),
            await db.Bookings.CountAsync(b => b.Status == BookingStatus.Confirmed)));

        members.ShouldBe(41); // the fixed member of DevSeeder plus 40 from Bogus / el miembro fijo de DevSeeder más 40 de Bogus
        bookings.ShouldBe(120);
        confirmed.ShouldBe(120);

        var again = await factory.InDbAsync(DevSeeder.TenantId, db => BulkSeeder.SeedAsync(db, factory.Clock, 40, 120, CancellationToken.None));
        again.ShouldBe((0, 0)); // same seed, same first id: nothing is added / misma semilla, mismo primer id: no se agrega nada
    }

    [Fact]
    public async Task Bulk_seed_is_off_by_default()
    {
        using var factory = new ApiFactory().With("Seed:Enabled", "true");
        var members = await factory.InDbAsync(DevSeeder.TenantId, db => db.Members.CountAsync());
        members.ShouldBe(1);
    }
}
