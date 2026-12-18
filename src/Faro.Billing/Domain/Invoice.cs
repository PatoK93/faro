namespace Faro.Billing.Domain;

public enum InvoiceStatus
{
    /// <summary>Created when the charge is requested; no number yet (BR-51 numbers only what gets paid). / Creada al pedirse el cobro; sin número todavía (BR-51 numera solo lo que se cobra).</summary>
    Draft,

    /// <summary>Charged and numbered; immutable from here (BR-51). / Cobrada y numerada; inmutable desde acá (BR-51).</summary>
    Paid,

    /// <summary>The payment failed (declined or never answered): nothing was charged and the invoice never gets a number. / El pago falló (rechazado o sin respuesta): no se cobró nada y la factura nunca recibe número.</summary>
    Voided,

    /// <summary>It was paid and the charge was given back (compensation). The credit note of BR-52 is a later step. / Se pagó y el cobro se devolvió (compensación). La nota de crédito de BR-52 queda para un paso posterior.</summary>
    Refunded,
}

/// <summary>What an invoice bills: one booking (BR-50) or the monthly fee of a plan (BR-58). / Qué factura una factura: una reserva (BR-50) o la cuota mensual de un plan (BR-58).</summary>
public enum InvoiceKind
{
    Booking,
    MonthlyFee,
}

/// <summary>
/// Invoice of one booking (UC-60) or of one monthly plan fee (BR-58), owned by the Billing service. It keeps the booking by id and a snapshot of the amounts, so Billing never reads Bookings'
/// tables. Draft → Paid → Refunded, or Draft → Voided. The number is assigned when it is paid, which keeps the numbering free of gaps (BR-51).
/// Factura de una reserva (UC-60) o de una cuota mensual de un plan (BR-58), propiedad del servicio de Facturación. Guarda la reserva por id y una foto de los montos, así Facturación nunca lee las
/// tablas de Reservas. Borrador → Paga → Reembolsada, o Borrador → Anulada. El número se asigna al pagarse, lo que mantiene la numeración sin saltos (BR-51).
/// </summary>
public sealed class Invoice
{
    private Invoice()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    /// <summary>Booking billed; null for a monthly fee. / Reserva facturada; null en una cuota mensual.</summary>
    public Guid? BookingId { get; private set; }

    public InvoiceKind Kind { get; private set; }

    /// <summary>Member charged by a monthly fee; null for a booking invoice. / Miembro cobrado por una cuota mensual; null en una factura de reserva.</summary>
    public Guid? MemberId { get; private set; }

    /// <summary>Billed month "yyyy-MM" of a monthly fee; null for a booking invoice. / Mes facturado «yyyy-MM» de una cuota mensual; null en una factura de reserva.</summary>
    public string? Period { get; private set; }

    /// <summary>Idempotency key of the charge (BR-54): the same key never charges twice. / Clave de idempotencia del cobro (BR-54): la misma clave nunca cobra dos veces.</summary>
    public Guid PaymentKey { get; private set; }

    public decimal Net { get; private set; }

    public decimal Vat { get; private set; }

    public decimal Total { get; private set; }

    public Currency Currency { get; private set; }

    public string? Number { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public string? VoidReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    public static Invoice Draft(TenantId tenantId, Guid bookingId, Guid paymentKey, decimal net, decimal vat, decimal total, Currency currency, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        BookingId = bookingId,
        PaymentKey = paymentKey,
        Net = net,
        Vat = vat,
        Total = total,
        Currency = currency,
        Status = InvoiceStatus.Draft,
        CreatedAt = now,
    };

    /// <summary>BR-58: the monthly fee of a member for one period. One per (tenant, member, period). / BR-58: la cuota mensual de un miembro para un período. Una por (tenant, miembro, período).</summary>
    public static Invoice DraftMonthlyFee(TenantId tenantId, Guid memberId, string period, Guid paymentKey, decimal net, decimal vat, decimal total, Currency currency, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        Kind = InvoiceKind.MonthlyFee,
        MemberId = memberId,
        Period = period,
        PaymentKey = paymentKey,
        Net = net,
        Vat = vat,
        Total = total,
        Currency = currency,
        Status = InvoiceStatus.Draft,
        CreatedAt = now,
    };

    /// <summary>The charge was approved: the invoice gets its number and becomes immutable (BR-51). / El cobro se aprobó: la factura recibe su número y queda inmutable (BR-51).</summary>
    public void MarkPaid(string number, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        Require(Status == InvoiceStatus.Draft, InvoiceStatus.Paid);
        Number = number;
        IssuedAt = now;
        Status = InvoiceStatus.Paid;
    }

    /// <summary>The charge failed; no number is consumed. / El cobro falló; no se consume ningún número.</summary>
    public void Void(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Require(Status == InvoiceStatus.Draft, InvoiceStatus.Voided);
        VoidReason = reason;
        IssuedAt = null;
        Status = InvoiceStatus.Voided;
        _ = now;
    }

    /// <summary>
    /// UC-216: a monthly fee whose payment was rejected or never answered is charged again with a new idempotency key. It goes back to Draft; it never had a number, so the numbering stays gapless (BR-51).
    /// UC-216: una cuota mensual cuyo pago se rechazó o no respondió se cobra de nuevo con otra clave de idempotencia. Vuelve a Borrador; nunca tuvo número, así que la numeración sigue sin saltos (BR-51).
    /// </summary>
    public void ReopenForRetry(Guid newPaymentKey)
    {
        if (Kind != InvoiceKind.MonthlyFee)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-58", "Only a monthly fee can be charged again.");
        }

        Require(Status == InvoiceStatus.Voided, InvoiceStatus.Draft);
        PaymentKey = newPaymentKey;
        VoidReason = null;
        Status = InvoiceStatus.Draft;
    }

    /// <summary>Compensation: the paid charge was returned. / Compensación: el cobro pagado se devolvió.</summary>
    public void MarkRefunded(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Require(Status == InvoiceStatus.Paid, InvoiceStatus.Refunded);
        VoidReason = reason;
        Status = InvoiceStatus.Refunded;
    }

    private void Require(bool allowed, InvoiceStatus target)
    {
        if (!allowed)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-51", $"Cannot move an invoice from {Status} to {target}.");
        }
    }
}

public enum PaymentOutcome
{
    Approved,
    Declined,
    TimedOut,
}

/// <summary>One try to charge an invoice; kept as evidence of what happened (BR-53). / Un intento de cobrar una factura; queda como evidencia de lo ocurrido (BR-53).</summary>
public sealed class PaymentAttempt
{
    public Guid Id { get; set; }

    public TenantId TenantId { get; set; }

    public Guid InvoiceId { get; set; }

    public Guid PaymentKey { get; set; }

    public int Delivery { get; set; }

    public PaymentOutcome Outcome { get; set; }

    public string? Detail { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>Last number used per tenant and series (BR-51). / Último número usado por tenant y serie (BR-51).</summary>
public sealed class InvoiceCounter
{
    public TenantId TenantId { get; set; }

    public string Series { get; set; } = "";

    public long Last { get; set; }
}
