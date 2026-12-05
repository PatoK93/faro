using Shouldly;

namespace Faro.Domain.Tests;

public sealed class BookingLifecycleTests
{
    private readonly Scenario _s = new();

    private Booking PendingBooking() => _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0));

    private Booking ConfirmedBooking()
    {
        var booking = PendingBooking();
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]);
        return booking;
    }

    private static DateTimeOffset Start(Booking b) => b.Interval.Start;

    // BR-09 / BR-10
    [Fact]
    public void Confirm_moves_pending_to_confirmed_and_records_the_change()
    {
        var booking = PendingBooking();

        _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]);

        booking.Status.ShouldBe(BookingStatus.Confirmed);
        booking.History.Select(h => h.Status).ShouldBe([BookingStatus.Pending, BookingStatus.Confirmed]);
    }

    [Fact]
    public void Confirm_after_fifteen_minutes_fails_because_the_booking_expired()
    {
        var booking = PendingBooking();
        _s.Clock.Advance(TimeSpan.FromMinutes(15));

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]));

        ex.Code.ShouldBe(DomainErrorCode.BookingExpired);
        ex.Rule.ShouldBe("BR-09");
    }

    [Fact]
    public void Confirm_fails_when_the_member_got_blocked_in_the_meantime()
    {
        var booking = PendingBooking();
        _s.Member.BlockUntil(Scenario.Now.AddDays(7));

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]));

        ex.Code.ShouldBe(DomainErrorCode.MemberBlocked);
        booking.Status.ShouldBe(BookingStatus.Pending);
    }

    [Fact]
    public void Confirm_fails_when_the_space_is_no_longer_available()
    {
        var booking = PendingBooking();
        var rival = new Member(MemberId.New(), _s.Tenant.Id, "Rival Prueba", "rival@example.test");
        var clash = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), rival); // loaded without the first one

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking, clash]));

        ex.Code.ShouldBe(DomainErrorCode.SpaceNotAvailable);
    }

    [Fact]
    public void Confirm_fails_when_the_space_went_into_maintenance()
    {
        var booking = PendingBooking();
        _s.Room.StartMaintenance();

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]));

        ex.Code.ShouldBe(DomainErrorCode.SpaceUnderMaintenance);
    }

    [Fact]
    public void Confirm_for_a_suspended_tenant_is_rejected()
    {
        var booking = PendingBooking();
        _s.Tenant.Suspend();

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]));

        ex.Code.ShouldBe(DomainErrorCode.TenantSuspended);
    }

    [Fact]
    public void Pending_booking_expires_only_after_fifteen_minutes()
    {
        var booking = PendingBooking();

        booking.IsActiveAt(Scenario.Now.AddMinutes(14)).ShouldBeTrue();
        booking.IsActiveAt(Scenario.Now.AddMinutes(15)).ShouldBeFalse();

        Should.Throw<DomainException>(() => booking.Expire(Scenario.Now.AddMinutes(14)));
        booking.Expire(Scenario.Now.AddMinutes(15));

        booking.Status.ShouldBe(BookingStatus.Expired);
    }

    // BR-11
    [Fact]
    public void Check_in_opens_fifteen_minutes_before_start()
    {
        var booking = ConfirmedBooking();

        var ex = Should.Throw<DomainException>(() => booking.CheckIn(Start(booking).AddMinutes(-16)));
        ex.Code.ShouldBe(DomainErrorCode.CheckInTooEarly);

        booking.CheckIn(Start(booking).AddMinutes(-15));
        booking.Status.ShouldBe(BookingStatus.CheckedIn);
    }

    [Fact]
    public void Check_in_closes_thirty_minutes_after_start()
    {
        var onTime = ConfirmedBooking();
        onTime.CheckIn(Start(onTime).AddMinutes(30));
        onTime.Status.ShouldBe(BookingStatus.CheckedIn);

        var late = _s.Book(_s.Booth, Scenario.Tuesday(14, 0, 15, 0));
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, late, [late]);

        var ex = Should.Throw<DomainException>(() => late.CheckIn(Start(late).AddMinutes(31)));
        ex.Code.ShouldBe(DomainErrorCode.CheckInWindowClosed);
    }

    [Fact]
    public void No_show_is_only_possible_after_the_check_in_window_closes()
    {
        var booking = ConfirmedBooking();

        Should.Throw<DomainException>(() => booking.MarkNoShow(Start(booking).AddMinutes(30)));

        booking.MarkNoShow(Start(booking).AddMinutes(31));
        booking.Status.ShouldBe(BookingStatus.NoShow);
    }

    [Fact]
    public void Checked_in_booking_can_be_completed()
    {
        var booking = ConfirmedBooking();
        booking.CheckIn(Start(booking));

        booking.Complete(booking.Interval.End);

        booking.Status.ShouldBe(BookingStatus.Completed);
    }

    [Fact]
    public void Pending_and_confirmed_bookings_can_be_cancelled_with_a_reason()
    {
        var pending = PendingBooking();
        pending.Cancel(Scenario.Now, "no longer needed");
        pending.Status.ShouldBe(BookingStatus.Cancelled);
        pending.CancellationReason.ShouldBe("no longer needed");

        var confirmed = _s.Book(_s.Booth, Scenario.Tuesday(14, 0, 15, 0));
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, confirmed, [confirmed]);
        confirmed.Cancel(Scenario.Now, "plans changed");
        confirmed.Status.ShouldBe(BookingStatus.Cancelled);
    }

    [Fact]
    public void Cancel_requires_a_reason()
    {
        Should.Throw<ArgumentException>(() => PendingBooking().Cancel(Scenario.Now, " "));
    }

    // Final states never go back
    // Los estados finales nunca vuelven atrás
    [Fact]
    public void Final_states_accept_no_further_transitions()
    {
        var cancelled = PendingBooking();
        cancelled.Cancel(Scenario.Now, "x");
        AssertFrozen(cancelled);

        var expired = _s.Book(_s.Booth, Scenario.Tuesday(14, 0, 15, 0));
        expired.Expire(Scenario.Now.AddMinutes(15));
        AssertFrozen(expired);

        var noShow = _s.Book(_s.Desk, Scenario.Tuesday(8, 0, 12, 0));
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, noShow, [noShow]);
        noShow.MarkNoShow(Start(noShow).AddHours(1));
        AssertFrozen(noShow);

        var completed = _s.Book(_s.Desk, Scenario.Tuesday(13, 0, 17, 0));
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, completed, [completed]);
        completed.CheckIn(Start(completed));
        completed.Complete(completed.Interval.End);
        AssertFrozen(completed);
    }

    [Fact]
    public void Invalid_transitions_report_a_typed_error()
    {
        var pending = PendingBooking();

        Should.Throw<DomainException>(() => pending.CheckIn(Start(pending))).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        Should.Throw<DomainException>(() => pending.Complete(Start(pending))).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        Should.Throw<DomainException>(() => pending.MarkNoShow(Start(pending).AddHours(2))).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
    }

    private static void AssertFrozen(Booking b)
    {
        var at = b.Interval.Start;
        Should.Throw<DomainException>(() => b.Confirm(at));
        Should.Throw<DomainException>(() => b.CheckIn(at));
        Should.Throw<DomainException>(() => b.Complete(at));
        Should.Throw<DomainException>(() => b.Cancel(at, "again"));
        Should.Throw<DomainException>(() => b.Expire(at.AddDays(1)));
        Should.Throw<DomainException>(() => b.MarkNoShow(at.AddDays(1)));
    }
}
