namespace Faro.Billing.Contracts;

// Public contract between Bookings (the saga orchestrator) and the Billing service (UC-60 to UC-65). Plain values only: these are the messages that
// travel over the queues, so a change here is a change of protocol (version the message, never reuse a field).
// Contrato público entre Reservas (orquestador de la saga) y el servicio de Facturación (UC-60 a UC-65). Solo valores simples: son los mensajes que
// viajan por las colas, así que un cambio acá es un cambio de protocolo (versionar el mensaje, nunca reutilizar un campo).

/// <summary>Queue names of the booking flow. Queues, not topics: the cloud Basic tier of Service Bus has no topics. / Nombres de las colas del flujo. Colas y no topics: el plan Basic de Service Bus en la nube no tiene topics.</summary>
public static class Queues
{
    /// <summary>Bookings to Billing: commands. / De Reservas a Facturación: comandos.</summary>
    public const string BillingCommands = "billing.commands";

    /// <summary>Billing to Bookings: replies. / De Facturación a Reservas: respuestas.</summary>
    public const string BookingReplies = "bookings.replies";
}

/// <summary>Saga step 1: invoice the booking and charge it. <paramref name="PaymentKey"/> is the idempotency key of the charge (BR-54). / Paso 1 de la saga: facturar y cobrar la reserva. <paramref name="PaymentKey"/> es la clave de idempotencia del cobro (BR-54).</summary>
public sealed record ChargeBookingRequested(Guid TenantId, Guid BookingId, Guid MemberId, decimal Net, decimal Vat, decimal Total, string Currency, Guid PaymentKey);

/// <summary>Compensation: the charge must be given back and the invoice voided (the booking could not be confirmed after paying). / Compensación: hay que devolver el cobro y anular la factura (la reserva no pudo confirmarse tras el pago).</summary>
public sealed record VoidInvoiceRequested(Guid TenantId, Guid BookingId, Guid PaymentKey, string Reason);

/// <summary>Reply: the payment was approved and the invoice issued with its number (BR-51). / Respuesta: el pago se aprobó y la factura se emitió con su número (BR-51).</summary>
public sealed record BookingPaymentApproved(Guid TenantId, Guid BookingId, Guid InvoiceId, string InvoiceNumber);

/// <summary>Reply: the provider declined the payment (BR-53). / Respuesta: el proveedor rechazó el pago (BR-53).</summary>
public sealed record BookingPaymentRejected(Guid TenantId, Guid BookingId, string Reason);

/// <summary>Reply: the provider never answered after every attempt (BR-53); nothing was charged. / Respuesta: el proveedor nunca respondió tras todos los intentos (BR-53); no se cobró nada.</summary>
public sealed record BookingPaymentTimedOut(Guid TenantId, Guid BookingId);

/// <summary>Reply to the compensation: the charge was refunded and the invoice is void. / Respuesta a la compensación: el cobro se reembolsó y la factura quedó anulada.</summary>
public sealed record InvoiceVoided(Guid TenantId, Guid BookingId);

/// <summary>
/// Monthly plan fee of one member for one period (BR-58, UC-214). <paramref name="Period"/> is "yyyy-MM" (UTC). <paramref name="PaymentKey"/> is derived from tenant, member and period, so the same month never charges twice (BR-54). Billing answers nothing: nobody waits for it.
/// Cuota mensual del plan de un miembro para un período (BR-58, UC-214). <paramref name="Period"/> es «yyyy-MM» (UTC). <paramref name="PaymentKey"/> se deriva de tenant, miembro y período, así el mismo mes nunca cobra dos veces (BR-54). Facturación no responde nada: nadie lo espera.
/// </summary>
public sealed record ChargeMonthlyFeeRequested(Guid TenantId, Guid MemberId, Guid PlanId, string Period, decimal Net, decimal Vat, decimal Total, string Currency, Guid PaymentKey);

/// <summary>Read model of a monthly fee invoice. / Modelo de lectura de una factura de cuota mensual.</summary>
public sealed record MonthlyInvoiceDto(Guid Id, Guid MemberId, string Period, string? Number, string Status, decimal Net, decimal Vat, decimal Total, string Currency, DateTimeOffset CreatedAt, DateTimeOffset? IssuedAt, string? VoidReason);

/// <summary>
/// Idempotency keys of the monthly fee (BR-54, BR-58). Attempt 1 is the first charge; every retry of a rejected fee (UC-216) uses the next attempt, so the provider treats it as a new charge while a repeated message of the same attempt never charges twice.
/// Claves de idempotencia de la cuota mensual (BR-54, BR-58). El intento 1 es el primer cobro; cada reintento de una cuota rechazada (UC-216) usa el intento siguiente, así el proveedor lo trata como un cobro nuevo y un mensaje repetido del mismo intento nunca cobra dos veces.
/// </summary>
public static class MonthlyFeeKeys
{
    public static Guid PaymentKey(Guid tenantId, Guid memberId, string period, int attempt = 1)
    {
        ArgumentNullException.ThrowIfNull(period);
        var text = attempt <= 1 ? $"monthly-fee:{tenantId:N}:{memberId:N}:{period}" : $"monthly-fee:{tenantId:N}:{memberId:N}:{period}:{attempt}";
        return new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))[..16]);
    }
}

/// <summary>Read model of an invoice, served by the Billing service over HTTP. / Modelo de lectura de una factura, servido por el servicio de Facturación por HTTP.</summary>
public sealed record InvoiceDto(Guid Id, Guid BookingId, string? Number, string Status, decimal Net, decimal Vat, decimal Total, string Currency, DateTimeOffset CreatedAt, DateTimeOffset? IssuedAt);

/// <summary>
/// Bookings to Billing (BR-52): a booking was cancelled with a refund, so a credit note linked to its invoice is due for <paramref name="RefundAmount"/> (tax included).
/// De Reservas a Facturación (BR-52): una reserva se canceló con reembolso, así que corresponde una nota de crédito vinculada a su factura por <paramref name="RefundAmount"/> (con impuesto).
/// </summary>
public sealed record CreditNoteRequested(Guid TenantId, Guid BookingId, decimal RefundAmount, string Reason);

/// <summary>Read model of a credit note, served by the Billing service over HTTP (UC-227). / Modelo de lectura de una nota de crédito, servido por el servicio de Facturación por HTTP (UC-227).</summary>
public sealed record CreditNoteDto(Guid Id, Guid InvoiceId, Guid BookingId, string Number, string InvoiceNumber, decimal Net, decimal Vat, decimal Total, string Currency, string Reason, DateTimeOffset IssuedAt);
