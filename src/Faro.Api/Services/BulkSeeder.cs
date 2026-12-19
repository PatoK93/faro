using Bogus;
using Faro.Api.Data;
using Faro.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Faro.Api.Services;

/// <summary>
/// Optional volume of synthetic data on top of <see cref="DevSeeder"/> (step 5B gap, ADR-032): Bogus with a fixed seed makes
/// the same members every run, so a demo or a load test can page through hundreds of bookings. Off by default (Seed:BulkMembers = 0).
/// Volumen opcional de datos sintéticos sobre <see cref="DevSeeder"/> (gap del paso 5B, ADR-032): Bogus con semilla fija crea
/// los mismos miembros en cada corrida, para paginar cientos de reservas en una demo o prueba de carga. Apagado por defecto (Seed:BulkMembers = 0).
/// Fictional data only; e-mails use the reserved example.test domain. / Solo datos ficticios; los correos usan el dominio reservado example.test.
/// </summary>
internal static class BulkSeeder
{
    public const int Seed = 20261219;

    public const int MaxMembers = 500;

    public const int MaxBookings = 1000;

    private const int FirstHour = 9;

    // One booking every 2 hours leaves the buffer between bookings of the same space free. / Una reserva cada 2 horas deja libre el margen entre reservas del mismo espacio.
    private const int SlotsPerDay = 5;

    /// <summary>
    /// Adds the members and confirmed bookings through the real <see cref="BookingScheduler"/>, so every business rule still applies.
    /// Idempotent: the first generated member id is fixed by the seed, so a second run finds it and does nothing.
    /// Agrega miembros y reservas confirmadas con el <see cref="BookingScheduler"/> real, así todas las reglas de negocio siguen valiendo.
    /// Idempotente: el primer id de miembro lo fija la semilla, así que una segunda corrida lo encuentra y no hace nada.
    /// </summary>
    /// <returns>How many members and bookings were added. / Cuántos miembros y reservas se agregaron.</returns>
    public static async Task<(int Members, int Bookings)> SeedAsync(
        FaroDbContext db, TimeProvider clock, int members, int bookings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(clock);
        members = Math.Clamp(members, 0, MaxMembers);
        bookings = Math.Clamp(bookings, 0, MaxBookings);
        if (members == 0)
        {
            return (0, 0);
        }

        db.UseTenant(DevSeeder.TenantId);
        var faker = new Faker("es") { Random = new Randomizer(Seed) };
        var generated = Enumerable.Range(0, members)
            .Select(_ => new { Id = faker.Random.Guid(), Name = faker.Name.FullName(), Email = $"{faker.Random.String2(10, "abcdefghjkmnpqrstuvwxyz23456789")}@example.test" })
            .ToList();
        var firstId = new MemberId(generated[0].Id);
        if (await db.Members.AnyAsync(m => m.Id == firstId, ct).ConfigureAwait(false))
        {
            return (0, 0);
        }

        var tenant = await db.Tenants.Include(t => t.Locations).Include(t => t.Spaces).Include(t => t.Plans).Include(t => t.PromoCodes).AsSplitQuery()
            .SingleAsync(t => t.Id == new TenantId(DevSeeder.TenantId), ct).ConfigureAwait(false);
        var newMembers = generated.Select(g => new Member(new MemberId(g.Id), tenant.Id, g.Name, g.Email)).ToList();
        db.Members.AddRange(newMembers);

        var created = new List<Booking>();
        var scheduler = new BookingScheduler(clock);
        // Flex desks only book 4 h or 8 h (BR-03), so the one-hour seed leaves them out. / Los escritorios flex solo se reservan 4 h u 8 h (BR-03), así que la semilla de una hora los deja afuera.
        var spaces = tenant.Spaces.Where(s => s.Type is SpaceType.MeetingRoom or SpaceType.PhoneBooth).ToList();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime).AddDays(2);
        for (var i = 0; i < bookings && spaces.Count > 0; i++)
        {
            var space = spaces[i % spaces.Count];
            var slot = i / spaces.Count;
            var day = Weekday(firstDay, slot / SlotsPerDay);
            var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(FirstHour + (2 * (slot % SlotsPerDay)), 0)), zone.GetUtcOffset(day.ToDateTime(new TimeOnly(FirstHour, 0))));
            var member = newMembers[i % newMembers.Count];
            try
            {
                var request = new BookingRequest(space.Id, new TimeInterval(start, start.AddHours(1)));
                var booking = scheduler.Create(tenant, member, request, created.Where(b => b.SpaceId == space.Id), created.Where(b => b.MemberId == member.Id));
                scheduler.Confirm(tenant, member, booking, created.Where(b => b.SpaceId == space.Id));
                created.Add(booking);
            }
            catch (DomainException)
            {
                // A rule refused this slot (closed day, lead time over 60 days...): skip it, the rest still load. / Una regla rechazó el turno: se saltea y el resto carga.
            }
        }

        db.Bookings.AddRange(created);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return (newMembers.Count, created.Count);
    }

    /// <summary>The n-th weekday from <paramref name="first"/> (0 = the first weekday on or after it). / El n-ésimo día hábil desde <paramref name="first"/> (0 = el primero desde esa fecha).</summary>
    private static DateOnly Weekday(DateOnly first, int n)
    {
        var day = first;
        for (var step = 0; ; step++)
        {
            while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                day = day.AddDays(1);
            }

            if (step == n)
            {
                return day;
            }

            day = day.AddDays(1);
        }
    }
}
