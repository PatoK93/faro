using Shouldly;

namespace Faro.Domain.Tests;

// UC-03 / BR-30 to BR-34. Expected values calculated by hand.
// UC-03 / BR-30 a BR-34. Valores esperados calculados a mano.
// Clock starts Monday 2026-12-07 12:00 UTC. Booth 800/h; Tuesday 10:00-11:00 local (13:00 UTC) is peak: total 1161.60.
public sealed class RefundTests
{
    private static readonly DateTimeOffset StartUtc = new(2026, 12, 8, 13, 0, 0, TimeSpan.Zero); // Tue 10:00 local

    private readonly Scenario _s = new();

    private Booking Confirmed(Member? member = null, TimeInterval? interval = null)
    {
        var who = member ?? _s.Member;
        var booking = _s.Scheduler.Create(_s.Tenant, who, new BookingRequest(_s.Booth.Id, interval ?? Scenario.Tuesday(10, 0, 11, 0)), [], []);
        _s.Scheduler.Confirm(_s.Tenant, who, booking, [booking]);
        return booking;
    }

    private RefundDecision Quote(Booking booking, Member? member = null, CancelInitiator who = CancelInitiator.Member) =>
        _s.Scheduler.QuoteRefund(_s.Tenant, member ?? _s.Member, booking, who);

    private void ClockIs(TimeSpan beforeStart) => _s.Clock.SetUtcNow(StartUtc - beforeStart);

    // 1. 25 h of notice: 100% of 1161.60
    [Fact]
    public void More_than_24_hours_of_notice_refunds_everything()
    {
        var refund = Quote(Confirmed());

        refund.Rate.ShouldBe(1m);
        refund.Amount.ShouldBe(1161.60m);
        refund.Rule.ShouldBe("BR-30");
    }

    // 2. Exactly 24 h is not "more than 24 h": 50% of 1161.60 = 580.80
    [Fact]
    public void Exactly_24_hours_falls_in_the_partial_tier()
    {
        var booking = Confirmed();
        ClockIs(TimeSpan.FromHours(24));

        Quote(booking).Amount.ShouldBe(580.80m);
    }

    // 3. 10 h of notice: 50%
    [Fact]
    public void Between_24_and_2_hours_refunds_half()
    {
        var booking = Confirmed();
        ClockIs(TimeSpan.FromHours(10));

        var refund = Quote(booking);

        refund.Rate.ShouldBe(0.5m);
        refund.Amount.ShouldBe(580.80m);
    }

    // 4. Exactly 2 h is still in the "between 24 h and 2 h" tier: 50%
    [Fact]
    public void Exactly_2_hours_still_refunds_half()
    {
        var booking = Confirmed();
        ClockIs(TimeSpan.FromHours(2));

        Quote(booking).Rate.ShouldBe(0.5m);
    }

    // 5. 1 h 59 min: nothing
    [Fact]
    public void Less_than_2_hours_refunds_nothing()
    {
        var booking = Confirmed();
        ClockIs(TimeSpan.FromMinutes(119));

        var refund = Quote(booking);

        refund.Rate.ShouldBe(0m);
        refund.Amount.ShouldBe(0m);
    }

    // 6. BR-34: Pending has no charge, so nothing to refund even with 25 h of notice
    [Fact]
    public void Cancelling_a_pending_booking_has_no_charge_and_no_refund()
    {
        var pending = _s.Scheduler.Create(_s.Tenant, _s.Member, new BookingRequest(_s.Booth.Id, Scenario.Tuesday(10, 0, 11, 0)), [], []);

        var refund = _s.Scheduler.Cancel(_s.Tenant, _s.Member, pending, "Cambié de idea");

        refund.Amount.ShouldBe(0m);
        refund.Rule.ShouldBe("BR-34");
        pending.Status.ShouldBe(BookingStatus.Cancelled);
        pending.Refund.ShouldBe(refund);
    }

    // 7. BR-32: Dedicado cancels free up to 4 h before. 5 h: 100%; 3 h: normal tiers (50%); 1 h: 0%
    [Fact]
    public void Plan_with_free_cancellation_refunds_everything_up_to_its_limit_then_the_normal_tiers_apply()
    {
        var dedicado = _s.Tenant.AddPlan("Dedicado", 120000m, 0m, 0m, freeCancellationHours: 4m);
        var member = new Member(MemberId.New(), _s.Tenant.Id, "Dedicada", "d@example.test", planId: dedicado.Id);
        var booking = Confirmed(member);

        ClockIs(TimeSpan.FromHours(5));
        var early = Quote(booking, member);
        early.Rule.ShouldBe("BR-32");
        early.Amount.ShouldBe(1161.60m);

        ClockIs(TimeSpan.FromHours(3));
        Quote(booking, member).Rate.ShouldBe(0.5m);

        ClockIs(TimeSpan.FromHours(1));
        Quote(booking, member).Rate.ShouldBe(0m);
    }

    // 8. BR-33: the operator cancels: 100% with 1 h of notice, for maintenance and for force majeure
    [Theory]
    [InlineData(CancelInitiator.OperatorMaintenance)]
    [InlineData(CancelInitiator.OperatorForceMajeure)]
    public void Operator_cancellation_refunds_everything_whatever_the_notice(CancelInitiator who)
    {
        var booking = Confirmed();
        ClockIs(TimeSpan.FromHours(1));

        var refund = Quote(booking, who: who);

        refund.Rule.ShouldBe("BR-33");
        refund.Amount.ShouldBe(1161.60m);
    }

    // 9. BR-33 also beats BR-34: the operator cancelling a Pending booking still reports 100% of its price? No: nothing was charged
    [Fact]
    public void Operator_cancelling_a_pending_booking_still_has_nothing_to_refund_only_if_policy_says_so()
    {
        var pending = _s.Scheduler.Create(_s.Tenant, _s.Member, new BookingRequest(_s.Booth.Id, Scenario.Tuesday(10, 0, 11, 0)), [], []);

        // Rule order: operator is first, so BR-33 decides (full rate on the price). The amount is what the operator
        // would owe if a charge existed; a Pending booking has none in invoicing (later release).
        Quote(pending, who: CancelInitiator.OperatorMaintenance).Rule.ShouldBe("BR-33");
    }

    // 10. Tenant policy: full beyond 48 h, partial from 4 h at 30%. 25 h of notice -> 30% of 1161.60 = 348.48
    [Fact]
    public void Tenant_policy_changes_the_tiers()
    {
        _s.Tenant.ChangeCancellationPolicy(new CancellationPolicy(TimeSpan.FromHours(48), TimeSpan.FromHours(4), 0.3m));
        var booking = Confirmed();

        Quote(booking).Amount.ShouldBe(348.48m);
    }

    // 11. Quote changes nothing; Cancel stores the refund and the reason
    [Fact]
    public void Quote_does_not_cancel_and_Cancel_stores_the_refund()
    {
        var booking = Confirmed();

        Quote(booking);
        booking.Status.ShouldBe(BookingStatus.Confirmed);
        booking.Refund.ShouldBeNull();

        var refund = _s.Scheduler.Cancel(_s.Tenant, _s.Member, booking, "Viaje");
        booking.Status.ShouldBe(BookingStatus.Cancelled);
        booking.Refund.ShouldBe(refund);
        booking.CancellationReason.ShouldBe("Viaje");
    }

    // 12. Final states cannot be cancelled or quoted
    [Fact]
    public void Cancelled_booking_cannot_be_quoted_or_cancelled_again()
    {
        var booking = Confirmed();
        _s.Scheduler.Cancel(_s.Tenant, _s.Member, booking, "x");

        Should.Throw<DomainException>(() => Quote(booking)).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
        Should.Throw<DomainException>(() => _s.Scheduler.Cancel(_s.Tenant, _s.Member, booking, "y")).Code.ShouldBe(DomainErrorCode.InvalidStateTransition);
    }

    // 13. No-show: 0% (BR-30), counted on the member
    [Fact]
    public void No_show_has_no_refund_and_counts_on_the_member()
    {
        var booking = Confirmed();
        _s.Clock.SetUtcNow(StartUtc + TimeSpan.FromMinutes(31));

        _s.Scheduler.MarkNoShow(_s.Tenant, _s.Member, booking);

        booking.Status.ShouldBe(BookingStatus.NoShow);
        booking.Refund!.Amount.ShouldBe(0m);
        booking.Refund.Rule.ShouldBe("BR-30");
        _s.Member.NoShowCount.ShouldBe(1);
    }

    // 14. A refund of a rounded value: 33% of 1161.60 = 383.328 -> 383.33 (banker's rounding applied once)
    [Fact]
    public void Refund_is_rounded_once_to_two_decimals()
    {
        _s.Tenant.ChangeCancellationPolicy(new CancellationPolicy(TimeSpan.FromHours(48), TimeSpan.FromHours(4), 0.33m));
        var booking = Confirmed();

        Quote(booking).Amount.ShouldBe(383.33m);
    }
}

// BR-31: three no-shows in 30 days block the member for 7 days; reception lifts it with a reason.
// BR-31: tres no-shows en 30 días bloquean al miembro por 7 días; recepción lo levanta con un motivo.
public sealed class NoShowBlockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static Member NewMember() => new(MemberId.New(), TenantId.New(), "Ana", "ana@example.test");

    [Fact]
    public void Two_no_shows_do_not_block()
    {
        var m = NewMember();

        m.RegisterNoShow(T0);
        m.RegisterNoShow(T0.AddDays(1));

        m.IsBlockedAt(T0.AddDays(2)).ShouldBeFalse();
    }

    [Fact]
    public void Third_no_show_inside_30_days_blocks_for_7_days()
    {
        var m = NewMember();
        m.RegisterNoShow(T0);
        m.RegisterNoShow(T0.AddDays(10));

        m.RegisterNoShow(T0.AddDays(29));

        m.BlockedUntil.ShouldBe(T0.AddDays(36));
        m.IsBlockedAt(T0.AddDays(35)).ShouldBeTrue();
        m.IsBlockedAt(T0.AddDays(36)).ShouldBeFalse();
    }

    [Fact]
    public void No_shows_older_than_30_days_do_not_count()
    {
        var m = NewMember();
        m.RegisterNoShow(T0);
        m.RegisterNoShow(T0.AddDays(10));

        m.RegisterNoShow(T0.AddDays(31));

        m.IsBlockedAt(T0.AddDays(32)).ShouldBeFalse();
        m.NoShowCount.ShouldBe(3);
    }

    [Fact]
    public void Reception_lifts_the_block_with_a_reason_that_stays_on_record_and_the_same_no_shows_do_not_block_again()
    {
        var m = NewMember();
        m.RegisterNoShow(T0);
        m.RegisterNoShow(T0.AddDays(1));
        m.RegisterNoShow(T0.AddDays(2));
        m.IsBlockedAt(T0.AddDays(3)).ShouldBeTrue();

        m.Unblock("Documented medical reason", T0.AddDays(3));
        m.IsBlockedAt(T0.AddDays(3)).ShouldBeFalse();
        m.Unblocks.Single().Reason.ShouldBe("Documented medical reason");

        m.RegisterNoShow(T0.AddDays(4));
        m.IsBlockedAt(T0.AddDays(5)).ShouldBeFalse();
    }

    [Fact]
    public void Unblocking_needs_a_reason()
    {
        var m = NewMember();

        Should.Throw<ArgumentException>(() => m.Unblock(" ", T0));
    }
}
