using Faro.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Faro.Billing.Application;

/// <summary>Database port of the Billing service: its own tables and the messaging tables. / Puerto de base de datos del servicio de Facturación: sus tablas y las de mensajería.</summary>
public interface IBillingDb : ITenantScope, IMessagingDb
{
    DbSet<Invoice> Invoices { get; }

    DbSet<PaymentAttempt> PaymentAttempts { get; }

    DbSet<CreditNote> CreditNotes { get; }

    /// <summary>
    /// Next correlative number of the series for the current tenant, taken under a lock held until the transaction ends: two payments never get the same
    /// number and a rolled-back payment leaves no gap (BR-51).
    /// Próximo número correlativo de la serie para el tenant actual, tomado bajo un bloqueo retenido hasta el fin de la transacción: dos pagos nunca reciben
    /// el mismo número y un pago revertido no deja un salto (BR-51).
    /// </summary>
    Task<string> NextInvoiceNumberAsync(string series, CancellationToken cancellationToken);
}

/// <summary>
/// The external payment provider, simulated (BR-53). Every charge carries an idempotency key (BR-54): asking again with the same key returns the
/// first answer and never charges twice, even if the first call "timed out" after the money moved.
/// El proveedor de pagos externo, simulado (BR-53). Todo cobro lleva una clave de idempotencia (BR-54): volver a pedir con la misma clave devuelve la
/// primera respuesta y nunca cobra dos veces, aun si la primera llamada dio «timeout» después de mover el dinero.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Throws <see cref="PaymentTimeoutException"/> when the provider does not answer. / Lanza <see cref="PaymentTimeoutException"/> si el proveedor no responde.</summary>
    Task<PaymentResult> ChargeAsync(Guid idempotencyKey, decimal amount, string currency, CancellationToken cancellationToken);

    /// <summary>Gives a charge back; idempotent by key. Returns false if there was nothing to refund. / Devuelve un cobro; idempotente por clave. Retorna false si no había nada que devolver.</summary>
    Task<bool> RefundAsync(Guid idempotencyKey, CancellationToken cancellationToken);

    /// <summary>How many times the money was charged for a key (the evidence a test or an operator checks). / Cuántas veces se cobró el dinero para una clave (la evidencia que mira un test o un operador).</summary>
    Task<int> ChargeCountAsync(Guid idempotencyKey, CancellationToken cancellationToken);
}

public sealed record PaymentResult(bool Approved, string? Reason);

public sealed class PaymentTimeoutException : Exception
{
    public PaymentTimeoutException()
        : base("The payment provider did not answer.")
    {
    }

    public PaymentTimeoutException(string message)
        : base(message)
    {
    }

    public PaymentTimeoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class BillingOptions
{
    public const string Section = "Billing";

    /// <summary>Tries before a provider that never answers is declared timed out (must stay below Messaging:MaxDeliveryCount). / Intentos antes de dar por vencido a un proveedor que nunca responde (debe quedar por debajo de Messaging:MaxDeliveryCount).</summary>
    public int MaxChargeAttempts { get; set; } = 3;

    public string InvoiceSeries { get; set; } = "A";

    /// <summary>Series of the credit notes (BR-52), numbered apart from the invoices. / Serie de las notas de crédito (BR-52), numeradas aparte de las facturas.</summary>
    public string CreditNoteSeries { get; set; } = "NC";
}
