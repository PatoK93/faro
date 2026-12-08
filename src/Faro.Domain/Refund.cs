namespace Faro.Domain;

/// <summary>Who cancels: it changes the refund (BR-33). / Quién cancela: cambia el reembolso (BR-33).</summary>
public enum CancelInitiator
{
    Member,
    OperatorMaintenance,
    OperatorForceMajeure,
}

/// <summary>
/// Refund outcome: rate, amount and the rule that decided it, so it can be explained and audited.
/// Resultado del reembolso: porcentaje, monto y la regla que lo decidió, para poder explicarlo y auditarlo.
/// </summary>
public sealed record RefundDecision(decimal Rate, decimal Amount, string Rule, string Explanation);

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

/// <summary>What a refund rule looks at. / Lo que mira una regla de reembolso.</summary>
public sealed record RefundContext(
    BookingStatus Status,
    TimeSpan TimeToStart,
    decimal Total,
    CancelInitiator Initiator,
    decimal? PlanFreeCancellationHours,
    CancellationPolicy Policy);

/// <summary>
/// One refund rule. Returns a decision when it applies, or null to let the next rule try.
/// Una regla de reembolso. Devuelve una decisión si aplica, o null para que pruebe la siguiente.
/// </summary>
public interface IRefundRule
{
    RefundDecision? Evaluate(RefundContext context);
}

internal static class RefundMath
{
    // Banker's rounding to 2 decimals, once (same convention as BR-26). / Redondeo bancario a 2 decimales, una vez (misma convención que BR-26).
    public static RefundDecision Of(RefundContext c, decimal rate, string rule, string why) =>
        new(rate, decimal.Round(c.Total * rate, 2, MidpointRounding.ToEven), rule, why);
}

/// <summary>BR-33: the operator cancels for maintenance or force majeure: 100% whatever the notice. / BR-33: cancela el operador por mantenimiento o fuerza mayor: 100% sin importar la anticipación.</summary>
public sealed class OperatorCancelRule : IRefundRule
{
    public RefundDecision? Evaluate(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Initiator == CancelInitiator.Member
            ? null
            : RefundMath.Of(context, 1m, "BR-33", "The operator cancelled: full refund.");
    }
}

/// <summary>BR-34: a Pending booking was never charged: no charge and no refund. / BR-34: una reserva Pendiente nunca se cobró: ni cargo ni reembolso.</summary>
public sealed class PendingBookingRule : IRefundRule
{
    public RefundDecision? Evaluate(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Status == BookingStatus.Pending
            ? new RefundDecision(0m, 0m, "BR-34", "A pending booking has no charge to refund.")
            : null;
    }
}

/// <summary>BR-30: a no-show gets no refund. / BR-30: un no-show no tiene reembolso.</summary>
public sealed class NoShowRule : IRefundRule
{
    public RefundDecision? Evaluate(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Status == BookingStatus.NoShow
            ? new RefundDecision(0m, 0m, "BR-30", "No-show: no refund.")
            : null;
    }
}

/// <summary>
/// BR-32: plans with free cancellation (Dedicado: 4 h) refund 100% when the notice is that long or more; otherwise the normal tiers apply.
/// BR-32: los planes con cancelación gratuita (Dedicado: 4 h) reembolsan 100% si la anticipación es esa o mayor; si no, rigen los tramos normales.
/// </summary>
public sealed class PlanFreeCancellationRule : IRefundRule
{
    public RefundDecision? Evaluate(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.PlanFreeCancellationHours is { } hours && context.TimeToStart >= TimeSpan.FromHours((double)hours)
            ? RefundMath.Of(context, 1m, "BR-32", $"The plan cancels free up to {hours} h before the start.")
            : null;
    }
}

/// <summary>BR-30: the time tiers of the tenant policy. Always decides, so it goes last. / BR-30: los tramos de tiempo de la política del tenant. Siempre decide, por eso va última.</summary>
public sealed class TimeTierRule : IRefundRule
{
    public RefundDecision? Evaluate(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var policy = context.Policy;
        if (context.TimeToStart > policy.FullRefundBeyond)
        {
            return RefundMath.Of(context, 1m, "BR-30", "More than the full-refund notice: 100%.");
        }

        if (context.TimeToStart >= policy.PartialRefundFrom)
        {
            return RefundMath.Of(context, policy.PartialRate, "BR-30", $"Between the notice limits: {policy.PartialRate:P0}.");
        }

        return new RefundDecision(0m, 0m, "BR-30", "Less than the minimum notice: no refund.");
    }
}

/// <summary>
/// Refund as an ordered list of rules where the first one that applies decides (unlike pricing, which accumulates).
/// Order: operator, pending, no-show, plan free cancellation, time tiers.
/// Reembolso como lista ordenada de reglas donde decide la primera que aplica (a diferencia del precio, que acumula).
/// Orden: operador, pendiente, no-show, cancelación gratuita del plan, tramos de tiempo.
/// </summary>
public sealed class RefundPolicy
{
    private readonly IReadOnlyList<IRefundRule> _rules;

    public RefundPolicy()
        : this([new OperatorCancelRule(), new PendingBookingRule(), new NoShowRule(), new PlanFreeCancellationRule(), new TimeTierRule()])
    {
    }

    public RefundPolicy(IReadOnlyList<IRefundRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
    }

    public RefundDecision Decide(RefundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var rule in _rules)
        {
            if (rule.Evaluate(context) is { } decision)
            {
                return decision;
            }
        }

        throw new InvalidOperationException("No refund rule applied; the rule list must end with a rule that always decides.");
    }
}
