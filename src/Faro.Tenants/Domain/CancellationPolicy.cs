namespace Faro.Tenants.Domain;

/// <summary>
/// Tenant cancellation policy: the time tiers of BR-30 (more than 24 h: full; from 2 h up to 24 h: partial; under 2 h: none).
/// Política de cancelación del tenant: los tramos de tiempo de BR-30 (más de 24 h: total; de 2 h hasta 24 h: parcial; menos de 2 h: nada).
/// </summary>
public sealed record CancellationPolicy
{
    public CancellationPolicy(TimeSpan fullRefundBeyond, TimeSpan partialRefundFrom, decimal partialRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(partialRefundFrom, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fullRefundBeyond, partialRefundFrom);
        ArgumentOutOfRangeException.ThrowIfNegative(partialRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(partialRate, 1m);

        FullRefundBeyond = fullRefundBeyond;
        PartialRefundFrom = partialRefundFrom;
        PartialRate = partialRate;
    }

    /// <summary>BR-30 defaults. / Valores por defecto de BR-30.</summary>
    public static CancellationPolicy Default { get; } = new(TimeSpan.FromHours(24), TimeSpan.FromHours(2), 0.5m);

    /// <summary>Strictly more notice than this: full refund. / Estrictamente más anticipación que esto: reembolso total.</summary>
    public TimeSpan FullRefundBeyond { get; }

    /// <summary>This much notice or more (and not beyond the full tier): partial refund. / Esta anticipación o más (sin llegar al tramo total): reembolso parcial.</summary>
    public TimeSpan PartialRefundFrom { get; }

    public decimal PartialRate { get; }
}
