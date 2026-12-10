namespace Faro.Bookings.Domain;

/// <summary>
/// Everything the calculator needs, already resolved: no entities, no I/O, so the pricing is pure and easy to test.
/// Todo lo que el calculador necesita, ya resuelto: sin entidades ni E/S, así el precio es puro y fácil de probar.
/// </summary>
public sealed record PricingInput(
    Currency Currency,
    decimal HourlyRate,
    bool IsMeetingRoom,
    TimeInterval Interval,
    TimeZoneInfo Zone,
    decimal VatRate,
    decimal PlanDiscountRate = 0m,
    decimal PromoDiscountRate = 0m,
    string? PromoCode = null,
    decimal IncludedHoursRemaining = 0m);

/// <summary>One 30-minute slot of the booking, priced step by step. / Una franja de 30 minutos de la reserva, con su precio paso a paso.</summary>
public sealed class PriceSlot(DateTimeOffset start, decimal baseAmount)
{
    public DateTimeOffset Start { get; } = start;

    public decimal Base { get; } = baseAmount;

    public decimal Surcharge { get; set; }

    public bool Covered { get; set; }

    public decimal Gross => Base + Surcharge;
}

/// <summary>Mutable state that travels through the pipeline. / Estado mutable que recorre el pipeline.</summary>
public sealed class PricingContext
{
    private readonly List<PriceSlot> _slots = [];
    private readonly List<PriceLine> _lines = [];

    public PricingContext(PricingInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Input = input;
        var slotRate = input.HourlyRate * (decimal)(BookingScheduler.Slot.TotalHours);
        for (var at = input.Interval.Start; at < input.Interval.End; at += BookingScheduler.Slot)
        {
            _slots.Add(new PriceSlot(at, slotRate));
        }
    }

    public PricingInput Input { get; }

    public IReadOnlyList<PriceSlot> Slots => _slots;

    public IReadOnlyList<PriceLine> Lines => _lines;

    /// <summary>Running amount: sum of the lines added so far. / Monto acumulado: suma de las líneas agregadas hasta ahora.</summary>
    public decimal Amount => _lines.Sum(l => l.Amount);

    public void Add(PriceStepKind kind, string description, decimal amount) => _lines.Add(new PriceLine(kind, description, amount));
}

/// <summary>
/// One rule of the price. Steps run in a fixed order (BR-25) and each one adds its own line.
/// Una regla del precio. Los pasos corren en orden fijo (BR-25) y cada uno agrega su línea.
/// </summary>
public interface IPricingStep
{
    void Apply(PricingContext context);
}

/// <summary>BR-20: hourly rate times hours, prorated by 30-minute slots. / BR-20: tarifa por hora por horas, prorrateado por franjas de 30 minutos.</summary>
public sealed class BasePriceStep : IPricingStep
{
    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Add(PriceStepKind.Base, $"Base: {context.Slots.Count} x 30 min", context.Slots.Sum(s => s.Base));
    }
}

/// <summary>
/// BR-21: Monday to Friday 10:00 to 16:00 (local time of the location) carries a 20% surcharge; a slot is peak when it starts inside that window.
/// BR-21: de lunes a viernes de 10:00 a 16:00 (hora local de la sede) hay un recargo del 20%; una franja es pico si empieza dentro de esa ventana.
/// </summary>
public sealed class PeakSurchargeStep : IPricingStep
{
    public const decimal Rate = 0.20m;
    public static readonly TimeOnly PeakStart = new(10, 0);
    public static readonly TimeOnly PeakEnd = new(16, 0);

    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var peak = 0;
        foreach (var slot in context.Slots)
        {
            if (IsPeak(slot.Start, context.Input.Zone))
            {
                slot.Surcharge = slot.Base * Rate;
                peak++;
            }
        }

        context.Add(PriceStepKind.PeakSurcharge, $"Peak surcharge {Rate:P0}: {peak} slots", context.Slots.Sum(s => s.Surcharge));
    }

    public static bool IsPeak(DateTimeOffset start, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(start, zone);
        var time = TimeOnly.FromTimeSpan(local.TimeOfDay);
        return local.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && time >= PeakStart && time < PeakEnd;
    }
}

/// <summary>
/// BR-23: included plan hours are consumed first, meeting rooms only, covering the earliest slots of the booking.
/// BR-23: las horas incluidas del plan se consumen primero, solo en salas de reunión, cubriendo las primeras franjas de la reserva.
/// </summary>
public sealed class IncludedHoursStep : IPricingStep
{
    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var covered = 0;
        if (context.Input.IsMeetingRoom && context.Input.IncludedHoursRemaining > 0)
        {
            var available = (int)decimal.Floor(context.Input.IncludedHoursRemaining / (decimal)BookingScheduler.Slot.TotalHours);
            foreach (var slot in context.Slots.Take(available))
            {
                slot.Covered = true;
                covered++;
            }
        }

        var amount = -context.Slots.Where(s => s.Covered).Sum(s => s.Gross);
        context.Add(PriceStepKind.IncludedHours, $"Included hours: {covered} slots covered", amount);
    }
}

/// <summary>
/// BR-22 and BR-24: plan discount or promo code, never both: the greater applies (the plan on a tie). It applies to the slots
/// not covered by included hours.
/// BR-22 y BR-24: descuento de plan o código promocional, nunca ambos: se aplica el mayor (el plan si empatan). Se aplica a las
/// franjas no cubiertas por horas incluidas.
/// </summary>
public sealed class DiscountStep : IPricingStep
{
    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var input = context.Input;
        var (rate, label) = input.PromoDiscountRate > input.PlanDiscountRate
            ? (input.PromoDiscountRate, $"Promo {input.PromoCode}")
            : (input.PlanDiscountRate, "Plan");

        var amount = -context.Slots.Where(s => !s.Covered).Sum(s => s.Gross) * rate;
        context.Add(PriceStepKind.Discount, $"Discount {label} {rate:P0}", amount);
    }
}

/// <summary>BR-28: VAT defined by the tenant, over the net price. / BR-28: IVA definido por el tenant, sobre el precio neto.</summary>
public sealed class VatStep : IPricingStep
{
    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Add(PriceStepKind.Vat, $"VAT {context.Input.VatRate:P1}", context.Amount * context.Input.VatRate);
    }
}

/// <summary>
/// BR-26: banker's rounding to 2 decimals, applied once on the total; the difference is its own line.
/// BR-26: redondeo bancario a 2 decimales, una sola vez sobre el total; la diferencia es una línea propia.
/// </summary>
public sealed class RoundingStep : IPricingStep
{
    public void Apply(PricingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var exact = context.Amount;
        context.Add(PriceStepKind.Rounding, "Rounding", decimal.Round(exact, 2, MidpointRounding.ToEven) - exact);
    }
}

/// <summary>
/// Pricing as a pipeline of steps in the fixed order of BR-25: base, peak surcharge, included hours, discount, taxes, rounding.
/// Adding a rule means adding a step; the breakdown comes out by itself. BR-27: the currency is the tenant's, with no conversion.
/// Precio como pipeline de pasos en el orden fijo de BR-25: base, recargo pico, horas incluidas, descuento, impuestos, redondeo.
/// Agregar una regla es agregar un paso; el desglose sale solo. BR-27: la moneda es la del tenant, sin conversión.
/// </summary>
public sealed class PriceCalculator
{
    private readonly IReadOnlyList<IPricingStep> _steps;

    public PriceCalculator()
        : this([new BasePriceStep(), new PeakSurchargeStep(), new IncludedHoursStep(), new DiscountStep(), new VatStep(), new RoundingStep()])
    {
    }

    public PriceCalculator(IReadOnlyList<IPricingStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = steps;
    }

    public PriceBreakdown Calculate(PricingInput input)
    {
        var context = new PricingContext(input);
        foreach (var step in _steps)
        {
            step.Apply(context);
        }

        var vat = context.Lines.Where(l => l.Kind == PriceStepKind.Vat).Sum(l => l.Amount);
        var net = context.Lines.Where(l => l.Kind is PriceStepKind.Base or PriceStepKind.PeakSurcharge or PriceStepKind.IncludedHours or PriceStepKind.Discount).Sum(l => l.Amount);
        var coveredHours = context.Slots.Count(s => s.Covered) * (decimal)BookingScheduler.Slot.TotalHours;
        return new PriceBreakdown(input.Currency, context.Lines, net, vat, context.Amount, coveredHours);
    }
}
