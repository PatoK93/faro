using Shouldly;

namespace Faro.Domain.Tests;

public sealed class BookingCreationTests
{
    private readonly Scenario _s = new();

    private static void ShouldFail(Action act, DomainErrorCode code, string rule)
    {
        var ex = Should.Throw<DomainException>(act);
        ex.Code.ShouldBe(code);
        ex.Rule.ShouldBe(rule);
    }

    [Fact]
    public void Valid_request_creates_a_pending_booking_with_fifteen_minutes_to_confirm()
    {
        var booking = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), attendees: 4);

        booking.Status.ShouldBe(BookingStatus.Pending);
        booking.TenantId.ShouldBe(_s.Tenant.Id);
        booking.ExpiresAt.ShouldBe(Scenario.Now + TimeSpan.FromMinutes(15));
        booking.History.Single().Status.ShouldBe(BookingStatus.Pending);
    }

    // BR-01
    [Fact]
    public void Intervals_are_half_open_so_touching_ones_do_not_overlap()
    {
        var a = Scenario.Tuesday(9, 0, 10, 0);
        var b = Scenario.Tuesday(10, 0, 11, 0);
        var c = Scenario.Tuesday(9, 30, 10, 30);

        a.Overlaps(b).ShouldBeFalse();
        b.Overlaps(a).ShouldBeFalse();
        a.Overlaps(c).ShouldBeTrue();
        c.Overlaps(b).ShouldBeTrue();
    }

    [Fact]
    public void Interval_rejects_end_not_after_start()
    {
        var t = Scenario.Now;
        Should.Throw<ArgumentException>(() => new TimeInterval(t, t));
        Should.Throw<ArgumentException>(() => new TimeInterval(t, t.AddMinutes(-1)));
    }

    // BR-02
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    [InlineData(480)]
    public void Duration_in_multiples_of_thirty_minutes_is_accepted(int minutes)
    {
        var start = Scenario.Tuesday(8, 0, 9, 0).Start;
        var interval = new TimeInterval(start, start.AddMinutes(minutes));

        Should.NotThrow(() => _s.Book(_s.Booth, interval));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(29)]
    [InlineData(45)]
    [InlineData(61)]
    public void Duration_below_thirty_or_not_a_multiple_is_rejected(int minutes)
    {
        var start = Scenario.Tuesday(8, 0, 9, 0).Start;
        var interval = new TimeInterval(start, start.AddMinutes(minutes));

        ShouldFail(() => _s.Book(_s.Room, interval), DomainErrorCode.InvalidDuration, "BR-02");
    }

    // BR-03
    [Fact]
    public void Rooms_and_booths_allow_up_to_eight_hours_but_not_more()
    {
        var start = Scenario.Tuesday(8, 0, 9, 0).Start;

        Should.NotThrow(() => _s.Book(_s.Room, new TimeInterval(start, start.AddHours(8))));
        ShouldFail(() => _s.Book(_s.Room, new TimeInterval(start, start.AddMinutes(510))), DomainErrorCode.DurationExceedsMaximum, "BR-03");
        ShouldFail(() => _s.Book(_s.Booth, new TimeInterval(start, start.AddMinutes(510))), DomainErrorCode.DurationExceedsMaximum, "BR-03");
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(8, true)]
    [InlineData(2, false)]
    [InlineData(6, false)]
    public void Flex_desks_are_booked_for_half_a_day_or_a_full_day(int hours, bool accepted)
    {
        var start = Scenario.Tuesday(8, 0, 9, 0).Start;
        var interval = new TimeInterval(start, start.AddHours(hours));

        if (accepted)
        {
            Should.NotThrow(() => _s.Book(_s.Desk, interval));
        }
        else
        {
            ShouldFail(() => _s.Book(_s.Desk, interval), DomainErrorCode.DurationExceedsMaximum, "BR-03");
        }
    }

    // BR-04
    [Theory]
    [InlineData(7, 0, 8, 0)]     // before opening
    [InlineData(19, 30, 20, 30)] // ends after closing
    [InlineData(20, 0, 21, 0)]   // after closing
    public void Booking_outside_opening_hours_is_rejected(int sh, int sm, int eh, int em)
    {
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(sh, sm, eh, em)), DomainErrorCode.OutsideOpeningHours, "BR-04");
    }

    [Fact]
    public void Booking_touching_opening_and_closing_times_is_accepted()
    {
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(8, 0, 9, 0)));
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(19, 0, 20, 0)));
    }

    [Fact]
    public void Closed_day_is_rejected()
    {
        // Sunday 2026-12-13
        // Domingo 2026-12-13
        ShouldFail(() => _s.Book(_s.Room, Scenario.Local(13, 10, 0, 11, 0)), DomainErrorCode.OutsideOpeningHours, "BR-04");
    }

    [Fact]
    public void Booking_that_crosses_midnight_local_time_is_rejected()
    {
        var interval = new TimeInterval(
            new DateTimeOffset(2026, 12, 8, 23, 0, 0, TimeSpan.FromHours(-3)),
            new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.FromHours(-3)));

        ShouldFail(() => _s.Book(_s.Room, interval), DomainErrorCode.OutsideOpeningHours, "BR-04");
    }

    [Fact]
    public void Opening_hours_are_evaluated_in_the_time_zone_of_the_location()
    {
        // 13:00 UTC is 10:00 in Buenos Aires: open. 09:00 UTC is 06:00 there: closed.
        // 13:00 UTC son las 10:00 en Buenos Aires: abierto. 09:00 UTC son las 06:00 allá: cerrado.
        var open = new TimeInterval(new DateTimeOffset(2026, 12, 8, 13, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 8, 14, 0, 0, TimeSpan.Zero));
        var closed = new TimeInterval(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

        Should.NotThrow(() => _s.Book(_s.Room, open));
        ShouldFail(() => _s.Book(_s.Room, closed), DomainErrorCode.OutsideOpeningHours, "BR-04");
    }

    // BR-05
    [Fact]
    public void Booking_needs_at_least_fifteen_minutes_of_notice()
    {
        // now = 09:00 local on Monday 2026-12-07
        // ahora = 09:00 local del lunes 2026-12-07
        ShouldFail(() => _s.Book(_s.Room, Scenario.Local(7, 9, 10, 10, 10)), DomainErrorCode.TooSoon, "BR-05");
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Local(7, 9, 15, 10, 15)));
    }

    [Fact]
    public void Booking_cannot_be_more_than_sixty_days_ahead()
    {
        // now + 60 days = Friday 2027-02-05 09:00 local
        // ahora + 60 días = viernes 2027-02-05 09:00 local
        var limit = new DateTimeOffset(2027, 2, 5, 9, 0, 0, TimeSpan.FromHours(-3));
        var onLimit = new TimeInterval(limit, limit.AddHours(1));
        var beyond = new TimeInterval(limit.AddMinutes(30), limit.AddMinutes(90));

        Should.NotThrow(() => _s.Book(_s.Room, onLimit));
        ShouldFail(() => _s.Book(_s.Room, beyond), DomainErrorCode.TooFarInAdvance, "BR-05");
    }

    // BR-06
    [Fact]
    public void Overlapping_booking_on_same_space_is_rejected()
    {
        var first = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));

        ShouldFail(
            () => _s.Book(_s.Booth, Scenario.Tuesday(10, 30, 11, 30), _s.NewMember(), existing: [first]),
            DomainErrorCode.SpaceNotAvailable,
            "BR-06");
    }

    [Fact]
    public void Adjacent_bookings_are_allowed_on_spaces_without_cleaning_buffer()
    {
        var first = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));

        Should.NotThrow(() => _s.Book(_s.Booth, Scenario.Tuesday(11, 0, 12, 0), _s.NewMember(), existing: [first]));
    }

    [Fact]
    public void Meeting_rooms_keep_a_ten_minute_cleaning_buffer_after_each_booking()
    {
        var existing = _s.Book(_s.Room, Scenario.Tuesday(11, 0, 12, 0));
        var other = _s.NewMember();

        // Starts right after: inside the buffer.
        // Empieza justo después: dentro del buffer.
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(12, 0, 13, 0), other, existing: [existing]), DomainErrorCode.SpaceNotAvailable, "BR-06");
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(12, 0, 12, 30), other, existing: [existing]), DomainErrorCode.SpaceNotAvailable, "BR-06");

        // Starts when the buffer ends: free.
        // Empieza cuando termina el buffer: libre.
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(12, 10, 13, 10), other, existing: [existing]));

        // Before the existing booking: the new booking needs its own buffer too.
        // Antes de la reserva existente: la nueva también necesita su propio buffer.
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 30, 11, 0), other, existing: [existing]), DomainErrorCode.SpaceNotAvailable, "BR-06");
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 10, 30), other, existing: [existing]));
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(10, 20, 10, 50), other, existing: [existing]));
    }

    [Fact]
    public void Cleaning_buffer_follows_the_tenant_setting()
    {
        var tenant = new Tenant(TenantId.New(), "Brujula Hub", Currency.Usd, cleaningBufferMinutes: 0);
        var loc = tenant.AddLocation("Centro", "Av. Siempre Viva 742", _s.Location.TimeZone, _s.Location.OpeningHours);
        var room = tenant.AddSpace(loc.Id, "Room", SpaceType.MeetingRoom, 4, 10m);
        var member = new Member(MemberId.New(), tenant.Id, "Beto Prueba", "beto@example.test");
        var first = _s.Scheduler.Create(tenant, member, new BookingRequest(room.Id, Scenario.Tuesday(10, 0, 11, 0)), [], []);

        Should.NotThrow(() => _s.Scheduler.Create(
            tenant,
            new Member(MemberId.New(), tenant.Id, "Cata Prueba", "cata@example.test"),
            new BookingRequest(room.Id, Scenario.Tuesday(11, 0, 12, 0)),
            [first],
            []));
    }

    [Fact]
    public void Unexpired_pending_booking_holds_the_space_but_expired_cancelled_or_other_space_do_not()
    {
        var other = _s.NewMember();
        var interval = Scenario.Tuesday(10, 0, 11, 0);
        var pending = _s.Book(_s.Booth, interval);

        ShouldFail(() => _s.Book(_s.Booth, interval, other, existing: [pending]), DomainErrorCode.SpaceNotAvailable, "BR-06");

        // Another space is not affected.
        // Otro espacio no se ve afectado.
        Should.NotThrow(() => _s.Book(_s.Room, interval, other, existing: [pending]));

        // Cancelled does not hold.
        // Una cancelada no retiene.
        var cancelled = _s.Book(_s.Booth, interval, _s.NewMember());
        cancelled.Cancel(Scenario.Now, "changed my mind");
        Should.NotThrow(() => _s.Book(_s.Booth, interval, other, existing: [cancelled]));

        // After 15 minutes the pending booking no longer holds the space (BR-09), even before the job marks it Expired.
        // A los 15 minutos la reserva pendiente ya no retiene el espacio (BR-09), aunque la tarea todavía no la marque Vencida.
        _s.Clock.Advance(TimeSpan.FromMinutes(15));
        Should.NotThrow(() => _s.Book(_s.Booth, interval, other, existing: [pending]));
    }

    // BR-07
    [Fact]
    public void Space_under_maintenance_accepts_no_new_bookings()
    {
        _s.Room.StartMaintenance();

        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)), DomainErrorCode.SpaceUnderMaintenance, "BR-07");

        _s.Room.EndMaintenance();
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)));
    }

    // BR-08
    [Fact]
    public void Member_cannot_hold_two_overlapping_bookings_even_in_different_spaces()
    {
        var first = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0));

        ShouldFail(
            () => _s.Book(_s.Booth, Scenario.Tuesday(10, 30, 11, 30), existing: [first]),
            DomainErrorCode.MemberHasOverlappingBooking,
            "BR-08");

        // Back to back is fine for the member (no cleaning buffer between different spaces).
        // Reservas seguidas están bien para el miembro (no hay buffer entre espacios distintos).
        Should.NotThrow(() => _s.Book(_s.Booth, Scenario.Tuesday(11, 0, 12, 0), existing: [first]));
    }

    // BR-12
    [Fact]
    public void Attendees_cannot_exceed_room_capacity()
    {
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), attendees: 6));
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(12, 0, 13, 0), attendees: 7), DomainErrorCode.CapacityExceeded, "BR-12");
    }

    [Fact]
    public void Attendees_must_be_at_least_one()
    {
        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), attendees: 0), DomainErrorCode.InvalidAttendees, "BR-12");
    }

    // BR-10 at creation
    // BR-10 al crear
    [Fact]
    public void Blocked_member_cannot_create_bookings()
    {
        _s.Member.BlockUntil(Scenario.Now.AddDays(7));

        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)), DomainErrorCode.MemberBlocked, "BR-10");
    }

    // BR-40
    [Fact]
    public void Member_from_another_tenant_is_rejected()
    {
        var foreign = new Member(MemberId.New(), TenantId.New(), "Otro Prueba", "otro@example.test");

        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), foreign), DomainErrorCode.CrossTenantOperation, "BR-40");
    }

    [Fact]
    public void Space_from_another_tenant_is_not_found()
    {
        var request = new BookingRequest(SpaceId.New(), Scenario.Tuesday(10, 0, 11, 0));

        ShouldFail(() => _s.Scheduler.Create(_s.Tenant, _s.Member, request, [], []), DomainErrorCode.SpaceNotFound, "BR-40");
    }

    // BR-42
    [Fact]
    public void Suspended_tenant_blocks_new_bookings_but_keeps_data()
    {
        _s.Tenant.Suspend();

        ShouldFail(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)), DomainErrorCode.TenantSuspended, "BR-42");
        _s.Tenant.Spaces.Count.ShouldBe(3);

        _s.Tenant.Reactivate();
        Should.NotThrow(() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0)));
    }

    // BR-41
    [Fact]
    public void Public_ids_are_random_guids()
    {
        var a = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0));
        var b = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0), _s.NewMember());

        a.Id.ShouldNotBe(b.Id);
        a.Id.Value.ShouldNotBe(Guid.Empty);
    }
}
