using Faro.Billing.Domain;
using Faro.Bookings.Application;
using Shouldly;

namespace Faro.Domain.Tests;

/// <summary>
/// UC-211 to UC-213 (BR-07, BR-57): a space goes into maintenance, its live bookings are marked and an operator moves them; and UC-214 (BR-58): the monthly fee.
/// UC-211 a UC-213 (BR-07, BR-57): un espacio entra en mantenimiento, sus reservas vivas se marcan y un operador las mueve; y UC-214 (BR-58): la cuota mensual.
/// </summary>
public sealed class RelocationTests
{
    private readonly Scenario _s = new();

    private Space RoomB() => _s.Tenant.AddSpace(_s.Location.Id, "Room B", SpaceType.MeetingRoom, 6, 5000m, SpaceAttributes.Screen);

    private Booking ConfirmedInRoom(int attendees = 4)
    {
        var booking = _s.Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), attendees: attendees);
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, booking, [booking]);
        return booking;
    }

    private Booking Flagged(Booking booking)
    {
        _s.Room.StartMaintenance();
        _s.Scheduler.FlagForRelocation([booking]).ShouldContain(booking);
        return booking;
    }

    private static void ShouldFail(Action act, DomainErrorCode code, string rule)
    {
        var ex = Should.Throw<DomainException>(act);
        ex.Code.ShouldBe(code);
        ex.Rule.ShouldBe(rule);
    }

    // BR-07
    [Fact]
    public void Maintenance_marks_live_bookings_that_have_not_started()
    {
        var pending = _s.Book(_s.Room, Scenario.Tuesday(9, 0, 10, 0));
        var confirmed = _s.Book(_s.Room, Scenario.Tuesday(10, 30, 11, 30), existing: [pending]);
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, confirmed, [pending, confirmed]);
        var cancelled = _s.Book(_s.Room, Scenario.Tuesday(14, 0, 15, 0), existing: [pending, confirmed]);
        _s.Scheduler.Cancel(_s.Tenant, _s.Member, cancelled, "changed my mind");

        _s.Room.StartMaintenance();
        var marked = _s.Scheduler.FlagForRelocation([pending, confirmed, cancelled]);

        marked.ShouldBe([pending, confirmed], ignoreOrder: true);
        pending.NeedsRelocation.ShouldBeTrue();
        confirmed.NeedsRelocation.ShouldBeTrue();
        cancelled.NeedsRelocation.ShouldBeFalse();
    }

    // BR-07
    [Fact]
    public void A_booking_that_already_started_is_not_marked()
    {
        var booking = ConfirmedInRoom();
        _s.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(70)); // Tuesday 10:10 local: the 10:00 booking already started
        _s.Scheduler.FlagForRelocation([booking]).ShouldBeEmpty();

        booking.NeedsRelocation.ShouldBeFalse();
    }

    // BR-07
    [Fact]
    public void Leaving_maintenance_clears_the_marks_and_never_reactivates_a_deactivated_space()
    {
        var booking = Flagged(ConfirmedInRoom());

        booking.ClearRelocationFlag();
        booking.NeedsRelocation.ShouldBeFalse();

        _s.Room.Deactivate();
        _s.Room.EndMaintenance();
        _s.Room.Status.ShouldBe(SpaceStatus.Inactive);
        ShouldFail(() => _s.Room.StartMaintenance(), DomainErrorCode.SpaceInactive, "UC-10");
    }

    // BR-57
    [Fact]
    public void Options_are_free_spaces_of_the_same_type_and_location_with_room_for_everyone()
    {
        var roomB = RoomB();
        var small = _s.Tenant.AddSpace(_s.Location.Id, "Room C", SpaceType.MeetingRoom, 2, 3000m);
        var busy = _s.Tenant.AddSpace(_s.Location.Id, "Room D", SpaceType.MeetingRoom, 6, 5000m);
        var other = _s.Book(busy, Scenario.Tuesday(10, 30, 11, 30), _s.NewMember());
        var booking = Flagged(ConfirmedInRoom(attendees: 4));

        var options = _s.Scheduler.RelocationOptions(_s.Tenant, booking, [other]);

        options.ShouldBe([roomB]);
        small.Capacity.ShouldBeLessThan(4);
        busy.Id.ShouldNotBe(roomB.Id);
    }

    // BR-57: the cleaning buffer of the neighbour counts like in any booking (BR-06).
    // BR-57: el buffer de limpieza del vecino cuenta como en cualquier reserva (BR-06).
    [Fact]
    public void Options_respect_the_cleaning_buffer()
    {
        var roomB = RoomB();
        var neighbour = _s.Book(roomB, Scenario.Tuesday(9, 0, 10, 0), _s.NewMember()); // ends 10:00, cleaning until 10:10
        var booking = Flagged(ConfirmedInRoom());

        _s.Scheduler.RelocationOptions(_s.Tenant, booking, [neighbour]).ShouldBeEmpty();
    }

    // BR-57
    [Fact]
    public void Options_skip_spaces_under_maintenance_or_deactivated()
    {
        var roomB = RoomB();
        var roomC = _s.Tenant.AddSpace(_s.Location.Id, "Room C", SpaceType.MeetingRoom, 6, 5000m);
        roomB.StartMaintenance();
        roomC.Deactivate();
        var booking = Flagged(ConfirmedInRoom());

        _s.Scheduler.RelocationOptions(_s.Tenant, booking, []).ShouldBeEmpty();
    }

    // BR-57
    [Fact]
    public void Relocate_moves_the_booking_and_keeps_time_price_and_status()
    {
        var roomB = RoomB();
        var booking = Flagged(ConfirmedInRoom());
        var interval = booking.Interval;
        var price = booking.Price.Total;

        _s.Scheduler.Relocate(_s.Tenant, booking, roomB.Id, []);

        booking.SpaceId.ShouldBe(roomB.Id);
        booking.NeedsRelocation.ShouldBeFalse();
        booking.Status.ShouldBe(BookingStatus.Confirmed);
        booking.Interval.ShouldBe(interval);
        booking.Price.Total.ShouldBe(price);
    }

    // BR-57
    [Fact]
    public void Relocate_needs_a_marked_booking()
    {
        var roomB = RoomB();
        var booking = ConfirmedInRoom();

        ShouldFail(() => _s.Scheduler.Relocate(_s.Tenant, booking, roomB.Id, []), DomainErrorCode.InvalidStateTransition, "BR-57");
        ShouldFail(() => _s.Scheduler.RelocationOptions(_s.Tenant, booking, []), DomainErrorCode.InvalidStateTransition, "BR-57");
    }

    // BR-57
    [Fact]
    public void Relocate_rejects_a_target_of_another_type_or_too_small()
    {
        var small = _s.Tenant.AddSpace(_s.Location.Id, "Room C", SpaceType.MeetingRoom, 2, 3000m);
        var booking = Flagged(ConfirmedInRoom(attendees: 4));

        ShouldFail(() => _s.Scheduler.Relocate(_s.Tenant, booking, _s.Booth.Id, []), DomainErrorCode.InvalidRelocationTarget, "BR-57");
        ShouldFail(() => _s.Scheduler.Relocate(_s.Tenant, booking, small.Id, []), DomainErrorCode.InvalidRelocationTarget, "BR-57");
        ShouldFail(() => _s.Scheduler.Relocate(_s.Tenant, booking, _s.Room.Id, []), DomainErrorCode.SpaceUnderMaintenance, "BR-07");
        booking.SpaceId.ShouldBe(_s.Room.Id);
    }

    // BR-06 holds when moving
    [Fact]
    public void Relocate_rejects_a_target_that_is_taken_at_that_time()
    {
        var roomB = RoomB();
        var taken = _s.Book(roomB, Scenario.Tuesday(10, 30, 11, 30), _s.NewMember());
        var booking = Flagged(ConfirmedInRoom());

        ShouldFail(() => _s.Scheduler.Relocate(_s.Tenant, booking, roomB.Id, [taken]), DomainErrorCode.SpaceNotAvailable, "BR-06");
        booking.NeedsRelocation.ShouldBeTrue();
    }

    // BR-57: cancelling the marked booking (the operator's other way out) drops the mark.
    // BR-57: cancelar la reserva marcada (la otra salida del operador) quita la marca.
    [Fact]
    public void Cancelling_a_marked_booking_drops_the_mark_and_refunds_in_full_for_maintenance()
    {
        var booking = Flagged(ConfirmedInRoom());

        var refund = _s.Scheduler.Cancel(_s.Tenant, _s.Member, booking, "space under maintenance", CancelInitiator.OperatorMaintenance);

        booking.NeedsRelocation.ShouldBeFalse();
        refund.Rate.ShouldBe(1m);
    }

    // BR-58
    [Fact]
    public void Monthly_fee_period_is_the_utc_month_and_the_key_is_stable()
    {
        IssueMonthlyFeesHandler.PeriodOf(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(-3))).ShouldBe("2027-01");
        var tenant = Guid.NewGuid();
        var member = Guid.NewGuid();

        IssueMonthlyFeesHandler.PaymentKeyOf(tenant, member, "2026-12").ShouldBe(IssueMonthlyFeesHandler.PaymentKeyOf(tenant, member, "2026-12"));
        IssueMonthlyFeesHandler.PaymentKeyOf(tenant, member, "2026-12").ShouldNotBe(IssueMonthlyFeesHandler.PaymentKeyOf(tenant, member, "2027-01"));
        IssueMonthlyFeesHandler.PaymentKeyOf(tenant, member, "2026-12").ShouldNotBe(IssueMonthlyFeesHandler.PaymentKeyOf(tenant, Guid.NewGuid(), "2026-12"));
    }

    // UC-216, NFR-112
    [Fact]
    public void A_voided_monthly_fee_reopens_with_a_new_key_and_only_a_voided_monthly_fee_does()
    {
        var invoice = Invoice.DraftMonthlyFee(_s.Tenant.Id, Guid.NewGuid(), "2026-12", Guid.NewGuid(), 100m, 21m, 121m, Currency.Ars, Scenario.Now);
        var newKey = Guid.NewGuid();
        Should.Throw<DomainException>(() => invoice.ReopenForRetry(newKey)); // still Draft / todavía Borrador

        invoice.Void("Declined", Scenario.Now);
        invoice.ReopenForRetry(newKey);

        invoice.Status.ShouldBe(InvoiceStatus.Draft);
        invoice.PaymentKey.ShouldBe(newKey);
        invoice.VoidReason.ShouldBeNull();
        invoice.Number.ShouldBeNull();

        var booking = Invoice.Draft(_s.Tenant.Id, Guid.NewGuid(), Guid.NewGuid(), 100m, 21m, 121m, Currency.Ars, Scenario.Now);
        booking.Void("Declined", Scenario.Now);
        Should.Throw<DomainException>(() => booking.ReopenForRetry(Guid.NewGuid())); // a booking invoice never reopens / una factura de reserva nunca se reabre
    }

    // BR-58, BR-51
    [Fact]
    public void A_monthly_fee_invoice_is_numbered_only_when_paid_and_belongs_to_no_booking()
    {
        var invoice = Invoice.DraftMonthlyFee(_s.Tenant.Id, Guid.NewGuid(), "2026-12", Guid.NewGuid(), 10000m, 2100m, 12100m, Currency.Ars, Scenario.Now);

        invoice.Kind.ShouldBe(InvoiceKind.MonthlyFee);
        invoice.BookingId.ShouldBeNull();
        invoice.Number.ShouldBeNull();

        invoice.MarkPaid("A-0000001", Scenario.Now);

        invoice.Status.ShouldBe(InvoiceStatus.Paid);
        invoice.Number.ShouldBe("A-0000001");
    }
}
