namespace Faro.Billing.Domain;

public enum InvoiceStatus
{
    /// <summary>Created from a confirmed booking; no number yet (numbering and charging arrive in v0.9). / Creada desde una reserva confirmada; aún sin número (numeración y cobro llegan en v0.9).</summary>
    Draft,
}

/// <summary>
/// Billing skeleton (v0.8): a draft invoice for a confirmed booking. It keeps the booking by id only and a snapshot of the total, so
/// Billing never reads Bookings' tables. Real invoicing (numbering, taxes, payment attempts) is v0.9.
/// Esqueleto de facturación (v0.8): una factura Borrador por reserva confirmada. Guarda la reserva solo por id y una foto del total,
/// así Facturación nunca lee las tablas de Reservas. La facturación real (numeración, impuestos, intentos de pago) es v0.9.
/// </summary>
public sealed class Invoice
{
    private Invoice()
    {
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid BookingId { get; private set; }

    public decimal Total { get; private set; }

    public Currency Currency { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Invoice Draft(TenantId tenantId, Guid bookingId, decimal total, Currency currency, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        BookingId = bookingId,
        Total = total,
        Currency = currency,
        Status = InvoiceStatus.Draft,
        CreatedAt = now,
    };
}
