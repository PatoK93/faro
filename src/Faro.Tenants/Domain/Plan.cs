namespace Faro.Tenants.Domain;

/// <summary>
/// Membership plan of a tenant: monthly price, room hours included per month and a discount on the rate (BR-22, BR-23).
/// Plan de membresía de un tenant: precio mensual, horas de sala incluidas por mes y descuento sobre la tarifa (BR-22, BR-23).
/// </summary>
public sealed class Plan
{
    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Plan() => Name = null!;

    public Plan(
        PlanId id,
        TenantId tenantId,
        string name,
        decimal monthlyPrice,
        decimal includedRoomHours,
        decimal discountRate,
        decimal? freeCancellationHours = null)
    {
        if (freeCancellationHours is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(freeCancellationHours));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(monthlyPrice);
        ArgumentOutOfRangeException.ThrowIfNegative(includedRoomHours);
        ArgumentOutOfRangeException.ThrowIfNegative(discountRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(discountRate, 1m);
        if (includedRoomHours % 0.5m != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(includedRoomHours), "Included hours must be a multiple of 0.5 (slots are 30 minutes).");
        }

        Id = id;
        TenantId = tenantId;
        Name = name;
        MonthlyPrice = monthlyPrice;
        IncludedRoomHours = includedRoomHours;
        DiscountRate = discountRate;
        FreeCancellationHours = freeCancellationHours;
    }

    public PlanId Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    /// <summary>Monthly fee, VAT excluded. Billed by invoicing (later release), not by the booking price. / Cuota mensual sin IVA. La cobra la facturación (release posterior), no el precio de la reserva.</summary>
    public decimal MonthlyPrice { get; }

    /// <summary>Meeting-room hours included per calendar month; unused hours do not carry over (BR-23). / Horas de sala incluidas por mes calendario; las no usadas no se acumulan (BR-23).</summary>
    public decimal IncludedRoomHours { get; }

    /// <summary>Discount as a fraction (0.10 = 10%) on the price with surcharge (BR-22). / Descuento como fracción (0.10 = 10%) sobre el precio con recargo (BR-22).</summary>
    public decimal DiscountRate { get; }

    /// <summary>Free cancellation up to this many hours before the start, or null (BR-32: Dedicado = 4). / Cancelación gratuita hasta esta cantidad de horas antes del inicio, o null (BR-32: Dedicado = 4).</summary>
    public decimal? FreeCancellationHours { get; }
}
