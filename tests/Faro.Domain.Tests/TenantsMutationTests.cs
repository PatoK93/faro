using Shouldly;

namespace Faro.Domain.Tests;

// Step 20 (UC-162, TD-45): tests added after reading the Stryker survivors of Faro.Tenants: constructor guards and the boundaries of dates and windows.
// Paso 20: pruebas agregadas tras leer los sobrevivientes de Stryker en Faro.Tenants: guardas de constructores y bordes de fechas y ventanas.
public sealed class TenantsMutationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly Scenario _s = new();

    private static OpeningHours Hours() => OpeningHours.Uniform([DayOfWeek.Monday], new TimeOnly(8, 0), new TimeOnly(20, 0));

    [Fact]
    public void CancellationPolicy_rejects_invalid_tiers_and_rates()
    {
        var day = TimeSpan.FromHours(24);
        var two = TimeSpan.FromHours(2);

        Should.Throw<ArgumentOutOfRangeException>(() => new CancellationPolicy(day, TimeSpan.FromHours(-1), 0.5m));
        Should.Throw<ArgumentOutOfRangeException>(() => new CancellationPolicy(two, two, 0.5m));
        Should.Throw<ArgumentOutOfRangeException>(() => new CancellationPolicy(day, two, -0.1m));
        Should.Throw<ArgumentOutOfRangeException>(() => new CancellationPolicy(day, two, 1.1m));
        _ = new CancellationPolicy(day, TimeSpan.Zero, 1m); // both borders are allowed / ambos bordes valen
    }

    [Fact]
    public void Location_Member_Tenant_Space_Plan_reject_bad_input()
    {
        Should.Throw<ArgumentException>(() => _s.Tenant.AddLocation(" ", "addr", Zone, Hours()));
        Should.Throw<ArgumentException>(() => _s.Tenant.AddLocation("n", " ", Zone, Hours()));
        Should.Throw<ArgumentNullException>(() => _s.Tenant.AddLocation("n", "addr", null!, Hours()));
        Should.Throw<ArgumentNullException>(() => _s.Tenant.AddLocation("n", "addr", Zone, null!));

        Should.Throw<ArgumentException>(() => new Member(MemberId.New(), _s.Tenant.Id, " ", "a@b.test"));
        Should.Throw<ArgumentException>(() => new Member(MemberId.New(), _s.Tenant.Id, "Ana", " "));

        Should.Throw<ArgumentException>(() => new Tenant(TenantId.New(), " ", Currency.Ars));
        Should.Throw<ArgumentOutOfRangeException>(() => new Tenant(TenantId.New(), "T", Currency.Ars, vatRate: -0.01m));
        Should.Throw<ArgumentOutOfRangeException>(() => new Tenant(TenantId.New(), "T", Currency.Ars, cleaningBufferMinutes: -1));
        Should.Throw<ArgumentNullException>(() => _s.Tenant.ChangeCancellationPolicy(null!));
        Should.Throw<DomainException>(() => _s.Tenant.AddSpace(LocationId.New(), "S", SpaceType.PhoneBooth, 1, 100m)); // the location must exist / la sede debe existir

        var loc = _s.Location.Id;
        Should.Throw<ArgumentException>(() => _s.Tenant.AddSpace(loc, " ", SpaceType.PhoneBooth, 1, 100m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddSpace(loc, "S", SpaceType.PhoneBooth, 0, 100m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddSpace(loc, "S", SpaceType.PhoneBooth, 1, -1m));
        Should.Throw<ArgumentException>(() => _s.Booth.Update(" ", 1, 100m, SpaceAttributes.None));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Booth.Update("S", 0, 100m, SpaceAttributes.None));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Booth.Update("S", 1, -1m, SpaceAttributes.None));

        Should.Throw<ArgumentException>(() => _s.Tenant.AddPlan(" ", 10m, 0m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddPlan("P", -1m, 0m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddPlan("P", 10m, -1m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddPlan("P", 10m, 0m, -0.1m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddPlan("P", 10m, 0m, 1.1m));
        Should.Throw<ArgumentOutOfRangeException>(() => _s.Tenant.AddPlan("P", 10m, 0m, 0m, -1m));
        _ = _s.Tenant.AddPlan("Zero notice", 10m, 0m, 0m, 0m); // 0 h of free cancellation is valid / 0 h es válido
    }

    [Fact]
    public void OpeningHours_rejects_null_and_equal_open_close()
    {
        Should.Throw<ArgumentNullException>(() => new OpeningHours(null!));
        Should.Throw<ArgumentNullException>(() => OpeningHours.Uniform(null!, new TimeOnly(8, 0), new TimeOnly(9, 0)));
        Should.Throw<ArgumentException>(() => new DailyHours(new TimeOnly(8, 0), new TimeOnly(8, 0)));
    }

    [Fact]
    public void PromoCode_validates_input_and_its_window_borders()
    {
        var from = T0;
        var until = T0.AddDays(10);

        Should.Throw<ArgumentException>(() => new PromoCode(" ", 0.1m, from, until, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PromoCode("X", 0m, from, until, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PromoCode("X", 1.1m, from, until, 1));
        Should.Throw<ArgumentOutOfRangeException>(() => new PromoCode("X", 0.1m, from, until, 0));
        Should.Throw<ArgumentException>(() => new PromoCode("X", 0.1m, from, from, 1));

        var promo = new PromoCode("X", 0.1m, from, until, 1);
        promo.IsValidAt(from).ShouldBeTrue();
        promo.IsValidAt(from.AddTicks(-1)).ShouldBeFalse();
        promo.IsValidAt(until).ShouldBeFalse();
        promo.IsValidAt(until.AddTicks(-1)).ShouldBeTrue();
    }

    [Fact]
    public void A_no_show_exactly_30_days_old_no_longer_counts()
    {
        var member = _s.NewMember();
        member.RegisterNoShow(T0);
        member.RegisterNoShow(T0.AddDays(1));
        member.RegisterNoShow(T0 + Member.NoShowWindow); // the first one is exactly 30 days old: out of the window / el primero tiene justo 30 días: fuera

        member.IsBlockedAt(T0 + Member.NoShowWindow).ShouldBeFalse();
    }
}
