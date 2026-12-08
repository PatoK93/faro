using Shouldly;

namespace Faro.Domain.Tests;

// UC-02 / BR-20 to BR-28. Expected values were calculated by hand (comments show the arithmetic).
// UC-02 / BR-20 a BR-28. Los valores esperados se calcularon a mano (los comentarios muestran la cuenta).
// Rates: Booth 800/h, Room 5000/h, Desk 1000/h. VAT 21%. Peak: Mon-Fri 10:00-16:00, +20%.
public sealed class PricingTests
{
    private readonly Scenario _s = new();

    private decimal TotalOf(Space space, TimeInterval interval, Member? member = null, string? promo = null, int attendees = 1) =>
        Book(space, interval, member, promo, attendees).Price.Total;

    private Booking Book(Space space, TimeInterval interval, Member? member = null, string? promo = null, int attendees = 1) =>
        _s.Scheduler.Create(
            _s.Tenant,
            member ?? _s.Member,
            new BookingRequest(space.Id, interval, attendees, promo),
            [],
            []);

    private Member MemberWith(Plan plan) => new(MemberId.New(), _s.Tenant.Id, "Con Plan", "plan@example.test", planId: plan.Id);

    // 1. Off-peak hour: 800 + 21% = 968.00
    [Fact]
    public void Off_peak_hour_is_base_plus_vat()
    {
        var price = Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0)).Price;

        price.Total.ShouldBe(968.00m);
        price.NetAmount.ShouldBe(800m);
        price.VatAmount.ShouldBe(168m);
        price.Currency.ShouldBe(Currency.Ars);
    }

    // 2. Peak hour: 800 + 160 = 960; VAT 201.60; total 1161.60
    [Fact]
    public void Peak_hour_carries_a_20_percent_surcharge() =>
        TotalOf(_s.Booth, Scenario.Tuesday(10, 0, 11, 0)).ShouldBe(1161.60m);

    // 3. Peak 30 min: 400 + 80 = 480; VAT 100.80; total 580.80
    [Fact]
    public void Half_hour_is_prorated_by_slot() =>
        TotalOf(_s.Booth, Scenario.Tuesday(10, 0, 10, 30)).ShouldBe(580.80m);

    // 4. 15:00-17:00: two peak slots (15:00, 15:30), two off-peak. 1600 + 2x80 = 1760; VAT 369.60; total 2129.60
    [Fact]
    public void Booking_crossing_the_end_of_peak_surcharges_only_the_peak_slots() =>
        TotalOf(_s.Booth, Scenario.Tuesday(15, 0, 17, 0)).ShouldBe(2129.60m);

    // 5. 09:00-11:00: two off-peak slots, two peak (10:00, 10:30). Same arithmetic: 2129.60
    [Fact]
    public void Booking_crossing_the_start_of_peak_surcharges_only_the_peak_slots() =>
        TotalOf(_s.Booth, Scenario.Tuesday(9, 0, 11, 0)).ShouldBe(2129.60m);

    // 6. Saturday has no peak: 800 + 168 = 968.00
    [Fact]
    public void Saturday_has_no_peak()
    {
        var saturday = Scenario.Local(12, 10, 0, 11, 0);

        TotalOf(_s.Booth, saturday).ShouldBe(968.00m);
    }

    // 7. Plan 10%, room off-peak hour: 5000 - 500 = 4500; VAT 945; total 5445.00
    [Fact]
    public void Plan_discount_applies_to_the_price()
    {
        var plan = _s.Tenant.AddPlan("Flex", 30000m, 0m, 0.10m);

        TotalOf(_s.Room, Scenario.Tuesday(8, 0, 9, 0), MemberWith(plan)).ShouldBe(5445.00m);
    }

    // 8. Plan 10%, room peak hour: (5000 + 1000) = 6000; -600 = 5400; VAT 1134; total 6534.00
    [Fact]
    public void Plan_discount_applies_after_the_peak_surcharge()
    {
        var plan = _s.Tenant.AddPlan("Flex", 30000m, 0m, 0.10m);

        TotalOf(_s.Room, Scenario.Tuesday(10, 0, 11, 0), MemberWith(plan)).ShouldBe(6534.00m);
    }

    // 9. 2 included hours, room peak hour: 6000 - 6000 = 0
    [Fact]
    public void Included_hours_can_cover_the_whole_booking()
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 2m, 0.20m);

        var price = Book(_s.Room, Scenario.Tuesday(10, 0, 11, 0), MemberWith(plan)).Price;

        price.Total.ShouldBe(0.00m);
        price.IncludedHoursCovered.ShouldBe(1m);
    }

    // 10. 1 included hour, room 10:00-12:00 (4 peak slots, each 2500 + 500 = 3000): 12000 - 6000 covered = 6000;
    //     excess with 20% discount: -1200 = 4800; VAT 1008; total 5808.00
    [Fact]
    public void Excess_over_included_hours_is_charged_with_the_plan_discount()
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 1m, 0.20m);

        var price = Book(_s.Room, Scenario.Tuesday(10, 0, 12, 0), MemberWith(plan)).Price;

        price.Total.ShouldBe(5808.00m);
        price.IncludedHoursCovered.ShouldBe(1m);
    }

    // 11. Included hours are for meeting rooms only: booth 1 h off-peak, plan 10%: 800 - 80 = 720; VAT 151.20; total 871.20
    [Fact]
    public void Included_hours_do_not_apply_to_booths()
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 5m, 0.10m);

        var price = Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0), MemberWith(plan)).Price;

        price.Total.ShouldBe(871.20m);
        price.IncludedHoursCovered.ShouldBe(0m);
    }

    // 12. Promo 15% beats plan 10%: booth peak hour 960 - 144 = 816; VAT 171.36; total 987.36
    [Fact]
    public void Promo_code_greater_than_the_plan_discount_wins()
    {
        _s.Tenant.AddPromoCode("spring15", 0.15m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(30), 10);
        var plan = _s.Tenant.AddPlan("Flex", 30000m, 0m, 0.10m);

        TotalOf(_s.Booth, Scenario.Tuesday(10, 0, 11, 0), MemberWith(plan), "SPRING15").ShouldBe(987.36m);
    }

    // 13. Promo 5% loses to plan 10%: 960 - 96 = 864; VAT 181.44; total 1045.44. They never add up.
    [Fact]
    public void Plan_discount_greater_than_the_promo_code_wins_and_they_never_stack()
    {
        _s.Tenant.AddPromoCode("SMALL5", 0.05m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(30), 10);
        var plan = _s.Tenant.AddPlan("Flex", 30000m, 0m, 0.10m);

        TotalOf(_s.Booth, Scenario.Tuesday(10, 0, 11, 0), MemberWith(plan), "small5").ShouldBe(1045.44m);
    }

    // 14. Banker's rounding, once: rate 0.01/h, 30 min = 0.005 -> 0.00 (ties to even); rate 0.03/h -> 0.015 -> 0.02
    [Fact]
    public void Rounding_is_bankers_and_applied_once_on_the_total()
    {
        var tenant = new Tenant(TenantId.New(), "Sin IVA", Currency.Usd, vatRate: 0m);
        var location = tenant.AddLocation("Sede", "Calle 1", TimeZoneInfo.Utc, OpeningHours.Uniform(Enum.GetValues<DayOfWeek>(), new TimeOnly(0, 0), new TimeOnly(23, 59)));
        var cheap = tenant.AddSpace(location.Id, "A", SpaceType.PhoneBooth, 1, 0.01m);
        var other = tenant.AddSpace(location.Id, "B", SpaceType.PhoneBooth, 1, 0.03m);
        var member = new Member(MemberId.New(), tenant.Id, "M", "m@example.test");
        var start = new DateTimeOffset(Scenario.Now.Year, Scenario.Now.Month, Scenario.Now.Day, 2, 0, 0, TimeSpan.Zero).AddDays(1); // off-peak
        var interval = new TimeInterval(start, start.AddMinutes(30));

        var a = _s.Scheduler.Create(tenant, member, new BookingRequest(cheap.Id, interval), [], []);
        var b = _s.Scheduler.Create(tenant, member, new BookingRequest(other.Id, interval), [], []);

        a.Price.Total.ShouldBe(0.00m);
        a.Price.Lines.Single(l => l.Kind == PriceStepKind.Rounding).Amount.ShouldBe(-0.005m);
        b.Price.Total.ShouldBe(0.02m);
        b.Price.Lines.Single(l => l.Kind == PriceStepKind.Rounding).Amount.ShouldBe(0.005m);
        a.Price.Currency.ShouldBe(Currency.Usd);
    }

    // 15. Tenant VAT 10.5%: 800 x 1.105 = 884.00
    [Fact]
    public void Vat_rate_is_defined_by_the_tenant()
    {
        var tenant = new Tenant(TenantId.New(), "IVA 10,5", Currency.Ars, vatRate: 0.105m);
        var location = tenant.AddLocation("Sede", "Calle 1", TimeZoneInfo.Utc, OpeningHours.Uniform(Enum.GetValues<DayOfWeek>(), new TimeOnly(0, 0), new TimeOnly(23, 59)));
        var booth = tenant.AddSpace(location.Id, "A", SpaceType.PhoneBooth, 1, 800m);
        var member = new Member(MemberId.New(), tenant.Id, "M", "m@example.test");
        var start = new DateTimeOffset(Scenario.Now.Year, Scenario.Now.Month, Scenario.Now.Day, 2, 0, 0, TimeSpan.Zero).AddDays(1);

        var price = _s.Scheduler.Create(tenant, member, new BookingRequest(booth.Id, new TimeInterval(start, start.AddHours(1))), [], []).Price;

        price.Total.ShouldBe(884.00m);
        price.VatAmount.ShouldBe(84m);
    }

    // 16. Flex desk half day 08:00-12:00: 8 slots of 500; 4 peak slots (10:00-12:00) x100 = 400; 4000 + 400 = 4400; VAT 924; total 5324.00
    [Fact]
    public void Flex_desk_half_day_is_priced_by_slot()
    {
        var price = Book(_s.Desk, Scenario.Tuesday(8, 0, 12, 0)).Price;

        price.Total.ShouldBe(5324.00m);
        price.Lines.Single(l => l.Kind == PriceStepKind.PeakSurcharge).Amount.ShouldBe(400m);
    }

    // 17. UC-02: the breakdown adds up exactly to the total, in every case above and more.
    [Theory]
    [InlineData(8, 0, 9, 0)]
    [InlineData(10, 0, 10, 30)]
    [InlineData(9, 30, 16, 30)]
    [InlineData(15, 30, 19, 0)]
    public void Breakdown_adds_up_exactly_to_the_total(int h1, int m1, int h2, int m2)
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 1.5m, 0.12m);
        _s.Tenant.AddPromoCode("X7", 0.07m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(30), 10);

        var price = Book(_s.Room, Scenario.Tuesday(h1, m1, h2, m2), MemberWith(plan), "x7").Price;

        price.LinesTotal.ShouldBe(price.Total);
        price.Total.ShouldBe(decimal.Round(price.Total, 2));
        price.Lines.Select(l => l.Kind).ShouldBe(
            [PriceStepKind.Base, PriceStepKind.PeakSurcharge, PriceStepKind.IncludedHours, PriceStepKind.Discount, PriceStepKind.Vat, PriceStepKind.Rounding]);
    }

    // 18. UC-01: a created booking is Pending and already carries its price.
    [Fact]
    public void Created_booking_is_pending_with_its_price()
    {
        var booking = Book(_s.Booth, Scenario.Tuesday(10, 0, 11, 0));

        booking.Status.ShouldBe(BookingStatus.Pending);
        booking.Price.Total.ShouldBe(1161.60m);
    }

    // 19. BR-23: hours are consumed first across the month; unused hours do not carry over.
    [Fact]
    public void Included_hours_are_consumed_across_bookings_of_the_same_month_and_reset_the_next_month()
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 2m, 0m);
        var member = MemberWith(plan);
        var first = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, Scenario.Tuesday(8, 0, 9, 0)), [], []);
        var second = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, Scenario.Tuesday(12, 0, 14, 0)), [], [first]);
        var third = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, Scenario.Tuesday(16, 0, 17, 0)), [], [first, second]);
        var january = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, new TimeInterval(
            new DateTimeOffset(2027, 1, 5, 8, 0, 0, TimeSpan.FromHours(-3)), new DateTimeOffset(2027, 1, 5, 9, 0, 0, TimeSpan.FromHours(-3)))), [], [first, second, third]);

        first.Price.IncludedHoursCovered.ShouldBe(1m);   // 2 h left -> 1 h
        second.Price.IncludedHoursCovered.ShouldBe(1m);  // 1 h left of 2 h requested
        third.Price.IncludedHoursCovered.ShouldBe(0m);   // none left
        january.Price.IncludedHoursCovered.ShouldBe(1m); // new month
    }

    // 20. BR-23 with BR-30 spirit: cancelling or expiring gives the hours back.
    [Fact]
    public void Cancelled_booking_gives_its_included_hours_back()
    {
        var plan = _s.Tenant.AddPlan("Equipo", 90000m, 1m, 0m);
        var member = MemberWith(plan);
        var first = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, Scenario.Tuesday(8, 0, 9, 0)), [], []);
        first.Cancel(Scenario.Now, "Cambio de planes");

        var second = _s.Scheduler.Create(_s.Tenant, member, new BookingRequest(_s.Room.Id, Scenario.Tuesday(12, 0, 13, 0)), [], [first]);

        second.Price.IncludedHoursCovered.ShouldBe(1m);
    }

    // 21. BR-24: unknown, not yet valid, expired and exhausted codes are rejected with a typed error.
    [Fact]
    public void Invalid_promo_codes_are_rejected()
    {
        _s.Tenant.AddPromoCode("FUTURE", 0.1m, Scenario.Now.AddDays(1), Scenario.Now.AddDays(5), 5);
        _s.Tenant.AddPromoCode("OLD", 0.1m, Scenario.Now.AddDays(-9), Scenario.Now.AddDays(-1), 5);
        var spent = _s.Tenant.AddPromoCode("SPENT", 0.1m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(5), 1);
        spent.Redeem();

        foreach (var code in new[] { "NOPE", "FUTURE", "OLD" })
        {
            Should.Throw<DomainException>(() => Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0), promo: code))
                .Code.ShouldBe(DomainErrorCode.PromoCodeInvalid);
        }

        Should.Throw<DomainException>(() => Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0), promo: "SPENT"))
            .Code.ShouldBe(DomainErrorCode.PromoCodeExhausted);
    }

    // 22. BR-24: usage is counted when the booking is confirmed; the last use can be taken only once.
    [Fact]
    public void Confirming_a_booking_counts_one_use_of_its_promo_code_and_respects_the_cap()
    {
        var promo = _s.Tenant.AddPromoCode("ONE", 0.1m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(5), 1);
        var other = _s.NewMember();
        var a = Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0), promo: "one");
        var b = _s.Scheduler.Create(_s.Tenant, other, new BookingRequest(_s.Booth.Id, Scenario.Tuesday(12, 0, 13, 0), 1, "ONE"), [], []);

        promo.Uses.ShouldBe(0);
        _s.Scheduler.Confirm(_s.Tenant, _s.Member, a, [a]);
        promo.Uses.ShouldBe(1);

        var ex = Should.Throw<DomainException>(() => _s.Scheduler.Confirm(_s.Tenant, other, b, [a, b]));
        ex.Code.ShouldBe(DomainErrorCode.PromoCodeExhausted);
        b.Status.ShouldBe(BookingStatus.Pending);
    }

    // 23. Promo codes are written in any case and trimmed.
    [Fact]
    public void Promo_code_lookup_ignores_case_and_spaces()
    {
        _s.Tenant.AddPromoCode("Verano", 0.10m, Scenario.Now.AddDays(-1), Scenario.Now.AddDays(5), 5);

        Book(_s.Booth, Scenario.Tuesday(8, 0, 9, 0), promo: "  vErAnO ").PromoCode.ShouldBe("VERANO");
    }
}
