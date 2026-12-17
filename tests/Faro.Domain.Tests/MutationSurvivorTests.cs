using Shouldly;

namespace Faro.Domain.Tests;

// Step 20 (UC-162): tests added after reading the Stryker survivors of Faro.Bookings (see docs/testing-strategy.md). Each one kills a real gap:
// null guards, boundaries, a tie, and values that only the description or a sum could reveal. Equivalent mutants are listed in the log.
// Paso 20 (UC-162): pruebas agregadas tras leer los sobrevivientes de Stryker en Faro.Bookings. Cada una mata un hueco real.
public sealed class MutationSurvivorTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private readonly Scenario _s = new();

    private static PricingInput Input(decimal rate = 800m, bool room = false, decimal plan = 0m, decimal promo = 0m, string? code = null, decimal included = 0m) =>
        new(Currency.Ars, rate, room, Scenario.Tuesday(10, 0, 11, 0), Zone, 0.21m, plan, promo, code, included);

    private static RefundContext Ctx(BookingStatus status, TimeSpan toStart, decimal? freeHours = null) =>
        new(status, toStart, 100m, CancelInitiator.Member, freeHours, null!);

    // ---- null guards / guardas de nulos ----

    [Fact]
    public void Scheduler_methods_reject_null_arguments()
    {
        var b = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));
        var none = Array.Empty<Booking>();
        var req = new BookingRequest(_s.Booth.Id, Scenario.Tuesday(12, 0, 13, 0));

        Should.Throw<ArgumentNullException>(() => _s.Scheduler.Create(null!, _s.Member, req, none, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.Create(_s.Tenant, null!, req, none, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.Create(_s.Tenant, _s.Member, null!, none, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.Create(_s.Tenant, _s.Member, req, null!, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.Create(_s.Tenant, _s.Member, req, none, null!));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.EnsureConfirmable(null!, _s.Member, b, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.EnsureConfirmable(_s.Tenant, null!, b, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.EnsureConfirmable(_s.Tenant, _s.Member, null!, none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.EnsureConfirmable(_s.Tenant, _s.Member, b, null!));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.FreeSlots(null!, _s.Booth.Id, new DateOnly(2026, 12, 8), TimeSpan.FromHours(1), none));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, new DateOnly(2026, 12, 8), TimeSpan.FromHours(1), null!));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.QuoteRefund(null!, _s.Member, b));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.QuoteRefund(_s.Tenant, null!, b));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.QuoteRefund(_s.Tenant, _s.Member, null!));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.MarkNoShow(null!, _s.Member, b));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.MarkNoShow(_s.Tenant, null!, b));
        Should.Throw<ArgumentNullException>(() => _s.Scheduler.MarkNoShow(_s.Tenant, _s.Member, null!));
    }

    [Fact]
    public void Pricing_steps_and_refund_rules_reject_a_null_context()
    {
        IPricingStep[] steps = [new BasePriceStep(), new PeakSurchargeStep(), new IncludedHoursStep(), new DiscountStep(), new VatStep(), new RoundingStep()];
        foreach (var step in steps)
        {
            Should.Throw<ArgumentNullException>(() => step.Apply(null!));
        }

        IRefundRule[] rules = [new OperatorCancelRule(), new PendingBookingRule(), new NoShowRule(), new PlanFreeCancellationRule(), new TimeTierRule()];
        foreach (var rule in rules)
        {
            Should.Throw<ArgumentNullException>(() => rule.Evaluate(null!));
        }

        Should.Throw<ArgumentNullException>(() => new PriceCalculator(null!));
        Should.Throw<ArgumentNullException>(() => new RefundPolicy(null!));
        Should.Throw<ArgumentNullException>(() => new RefundPolicy().Decide(null!));
    }

    // ---- tenant isolation on each entry point (BR-40) / aislamiento por tenant en cada entrada ----

    [Fact]
    public void Foreign_member_or_booking_is_rejected_by_every_operation()
    {
        var other = new Scenario();
        var mine = _s.Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));
        var theirs = other.Book(other.Booth, Scenario.Tuesday(10, 0, 11, 0));
        var none = Array.Empty<Booking>();

        static void Rejected(Action act) => Should.Throw<DomainException>(act).Code.ShouldBe(DomainErrorCode.CrossTenantOperation);

        Rejected(() => _s.Scheduler.EnsureConfirmable(_s.Tenant, _s.Member, theirs, none));
        Rejected(() => _s.Scheduler.EnsureConfirmable(_s.Tenant, other.Member, mine, none));
        Rejected(() => _s.Scheduler.QuoteRefund(_s.Tenant, _s.Member, theirs));
        Rejected(() => _s.Scheduler.QuoteRefund(_s.Tenant, other.Member, mine));
        Rejected(() => _s.Scheduler.MarkNoShow(_s.Tenant, _s.Member, theirs));
        Rejected(() => _s.Scheduler.MarkNoShow(_s.Tenant, other.Member, mine));
    }

    [Fact]
    public void FreeSlots_refuses_a_suspended_tenant_and_an_inactive_space()
    {
        var date = new DateOnly(2026, 12, 8);
        _s.Booth.Deactivate();
        Should.Throw<DomainException>(() => _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, date, TimeSpan.FromHours(1), []))
            .Code.ShouldBe(DomainErrorCode.SpaceInactive);

        _s.Tenant.Suspend();
        Should.Throw<DomainException>(() => _s.Scheduler.FreeSlots(_s.Tenant, _s.Room.Id, date, TimeSpan.FromHours(1), []))
            .Code.ShouldBe(DomainErrorCode.TenantSuspended);
    }

    // ---- lead-time boundaries in FreeSlots (BR-05) / bordes de anticipación ----

    [Fact]
    public void FreeSlots_includes_a_start_exactly_at_the_minimum_lead_time()
    {
        _s.Clock.SetUtcNow(Scenario.Now.AddMinutes(15)); // 09:15 local: the first start allowed is 09:30
        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, new DateOnly(2026, 12, 7), TimeSpan.FromHours(1), []);

        slots[0].Start.ShouldBe(_s.Clock.GetUtcNow() + BookingScheduler.MinLeadTime);
    }

    [Fact]
    public void FreeSlots_includes_a_start_exactly_at_the_maximum_lead_time()
    {
        var friday = new DateOnly(2027, 2, 5); // 60 days after the frozen clock, 09:00 local, an open day
        var slots = _s.Scheduler.FreeSlots(_s.Tenant, _s.Booth.Id, friday, TimeSpan.FromHours(1), []);

        slots.ShouldContain(i => i.Start == Scenario.Now + BookingScheduler.MaxLeadTime);
    }

    // ---- pricing ----

    [Fact]
    public void Peak_booking_splits_net_vat_and_total_and_counts_peak_slots()
    {
        var price = new PriceCalculator().Calculate(Input());

        price.NetAmount.ShouldBe(960m); // 800 + 20% peak
        price.VatAmount.ShouldBe(201.60m);
        price.Total.ShouldBe(1161.60m);
        price.Lines.ShouldContain(l => l.Kind == PriceStepKind.PeakSurcharge && l.Description.Contains("2 slots", StringComparison.Ordinal));
    }

    [Fact]
    public void Included_hours_report_how_many_slots_they_cover()
    {
        var price = new PriceCalculator().Calculate(Input(rate: 5000m, room: true, included: 1m));

        price.Lines.ShouldContain(l => l.Kind == PriceStepKind.IncludedHours && l.Description.Contains("2 slots covered", StringComparison.Ordinal));
    }

    [Fact]
    public void When_promo_and_plan_discount_tie_the_plan_is_the_label()
    {
        var price = new PriceCalculator().Calculate(Input(plan: 0.10m, promo: 0.10m, code: "X"));

        price.Lines.ShouldContain(l => l.Kind == PriceStepKind.Discount && l.Description.Contains("Plan", StringComparison.Ordinal));
    }

    // ---- refunds ----

    [Fact]
    public void No_show_never_refunds()
    {
        var d = new NoShowRule().Evaluate(Ctx(BookingStatus.NoShow, TimeSpan.FromDays(3)));

        d.ShouldNotBeNull().Amount.ShouldBe(0m);
        new NoShowRule().Evaluate(Ctx(BookingStatus.Confirmed, TimeSpan.FromDays(3))).ShouldBeNull();
    }

    [Fact]
    public void Free_cancellation_applies_at_exactly_the_plan_notice()
    {
        var rule = new PlanFreeCancellationRule();

        rule.Evaluate(Ctx(BookingStatus.Confirmed, TimeSpan.FromHours(4), 4m)).ShouldNotBeNull().Rate.ShouldBe(1m);
        rule.Evaluate(Ctx(BookingStatus.Confirmed, TimeSpan.FromHours(4) - TimeSpan.FromMinutes(1), 4m)).ShouldBeNull();
        rule.Evaluate(Ctx(BookingStatus.Confirmed, TimeSpan.FromHours(40), null)).ShouldBeNull();
    }
}
