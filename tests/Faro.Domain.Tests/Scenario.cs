using Microsoft.Extensions.Time.Testing;

namespace Faro.Domain.Tests;

/// <summary>
/// Shared fixture for domain tests. Time is frozen at Monday 2026-12-07 09:00 in Buenos Aires (12:00 UTC).
/// Opening hours: Monday to Friday 08:00 to 20:00, Saturday 09:00 to 13:00, Sunday closed.
/// Fixture compartido de los tests de dominio. El tiempo está congelado el lunes 2026-12-07 09:00 en Buenos Aires (12:00 UTC).
/// Horario de atención: lunes a viernes 08:00 a 20:00, sábado 09:00 a 13:00, domingo cerrado.
/// </summary>
internal sealed class Scenario
{
    public static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo BuenosAires = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    public Scenario()
    {
        Clock = new FakeTimeProvider(Now);
        Scheduler = new BookingScheduler(Clock);
        Tenant = new Tenant(TenantId.New(), "Nido Cowork", Currency.Ars);

        var hours = new Dictionary<DayOfWeek, DailyHours>
        {
            [DayOfWeek.Saturday] = new(new TimeOnly(9, 0), new TimeOnly(13, 0)),
        };
        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            hours[day] = new DailyHours(new TimeOnly(8, 0), new TimeOnly(20, 0));
        }

        Location = Tenant.AddLocation("Palermo", "Calle Falsa 123", BuenosAires, new OpeningHours(hours));
        Desk = Tenant.AddSpace(Location.Id, "Desk 1", SpaceType.FlexDesk, 1, 1000m);
        Room = Tenant.AddSpace(Location.Id, "Room A", SpaceType.MeetingRoom, 6, 5000m, SpaceAttributes.Screen);
        Booth = Tenant.AddSpace(Location.Id, "Booth 1", SpaceType.PhoneBooth, 1, 800m);
        Member = NewMember();
    }

    public FakeTimeProvider Clock { get; }

    public BookingScheduler Scheduler { get; }

    public Tenant Tenant { get; }

    public Location Location { get; }

    public Space Desk { get; }

    public Space Room { get; }

    public Space Booth { get; }

    public Member Member { get; }

    public Member NewMember() => new(MemberId.New(), Tenant.Id, "Ana Prueba", "ana@example.test");

    /// <summary>
    /// Interval in Buenos Aires local time (UTC-3, no DST).
    /// Intervalo en hora local de Buenos Aires (UTC-3, sin horario de verano).
    /// </summary>
    public static TimeInterval Local(int day, int startHour, int startMinute, int endHour, int endMinute)
    {
        var offset = TimeSpan.FromHours(-3);
        return new TimeInterval(
            new DateTimeOffset(2026, 12, day, startHour, startMinute, 0, offset),
            new DateTimeOffset(2026, 12, day, endHour, endMinute, 0, offset));
    }

    /// <summary>
    /// Tuesday 2026-12-08 interval, comfortably inside opening hours and lead time.
    /// Intervalo del martes 2026-12-08, bien dentro del horario de atención y la anticipación.
    /// </summary>
    public static TimeInterval Tuesday(int startHour, int startMinute, int endHour, int endMinute) =>
        Local(8, startHour, startMinute, endHour, endMinute);

    public Booking Book(Space space, TimeInterval interval, Member? member = null, int attendees = 1, IEnumerable<Booking>? existing = null)
    {
        var who = member ?? Member;
        var all = (existing ?? []).ToList();
        return Scheduler.Create(Tenant, who, new BookingRequest(space.Id, interval, attendees), all, all);
    }
}
