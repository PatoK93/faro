namespace Faro.Bookings.Domain;

/// <summary>
/// Which pricing step produced a line of the breakdown (BR-25, in calculation order).
/// Qué paso de precio produjo una línea del desglose (BR-25, en orden de cálculo).
/// </summary>
public enum PriceStepKind
{
    Base,
    PeakSurcharge,
    IncludedHours,
    Discount,
    Vat,
    Rounding,
}

/// <summary>One line of the breakdown; negative amounts reduce the price. / Una línea del desglose; los montos negativos reducen el precio.</summary>
public sealed record PriceLine(PriceStepKind Kind, string Description, decimal Amount);

/// <summary>
/// Price of a booking with the amount of every step (BR-25). Lines keep full precision; the only rounding is
/// the single final one (BR-26), shown as its own line, so the lines always add up to <see cref="Total"/>.
/// Precio de una reserva con el monto de cada paso (BR-25). Las líneas conservan toda la precisión; el único redondeo
/// es el final (BR-26), visible como línea propia, así que las líneas siempre suman <see cref="Total"/>.
/// </summary>
public sealed record PriceBreakdown(
    Currency Currency,
    IReadOnlyList<PriceLine> Lines,
    decimal NetAmount,
    decimal VatAmount,
    decimal Total,
    decimal IncludedHoursCovered)
{
    /// <summary>Sum of all lines; equals <see cref="Total"/>. / Suma de todas las líneas; es igual a <see cref="Total"/>.</summary>
    public decimal LinesTotal => Lines.Sum(l => l.Amount);
}
