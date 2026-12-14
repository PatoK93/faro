using Faro.Billing.Contracts;
using Faro.Messaging;
using Faro.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Faro.Billing.Application;

// Consumers of the Billing service (UC-60 to UC-62). Each runs inside the inbox transaction of the idempotent receiver, so a redelivered message never runs twice,
// and every answer goes to the outbox in that same transaction: the invoice change and its reply commit together or not at all (NFR-05).
// Consumidores del servicio de Facturación (UC-60 a UC-62). Cada uno corre dentro de la transacción del inbox del receptor idempotente, así un mensaje reentregado
// nunca corre dos veces, y toda respuesta va al outbox en esa misma transacción: el cambio de factura y su respuesta se confirman juntos o ninguno (NFR-05).

/// <summary>
/// UC-60: charge a booking. Creates the invoice (one per booking), asks the provider to charge with the booking's idempotency key and answers
/// approved, rejected or timed out. Approval numbers the invoice (BR-51).
/// UC-60: cobrar una reserva. Crea la factura (una por reserva), pide al proveedor cobrar con la clave de idempotencia de la reserva y responde
/// aprobado, rechazado o vencido. La aprobación numera la factura (BR-51).
/// </summary>
public sealed class ChargeBookingHandler(IBillingDb db, IPaymentProvider provider, IFaultInjector faults, IOptions<BillingOptions> options, TimeProvider clock)
    : IMessageHandler<ChargeBookingRequested>
{
    public async Task HandleAsync(ChargeBookingRequested message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.BookingId == message.BookingId, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            invoice = Invoice.Draft(new TenantId(message.TenantId), message.BookingId, message.PaymentKey, message.Net, message.Vat, message.Total, Enum.Parse<Currency>(message.Currency), now);
            db.Invoices.Add(invoice);
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            // A repeated request for a booking that already has an answer: say the same thing again, charge nothing. / Pedido repetido de una reserva que ya tiene respuesta: repetir la misma respuesta, no cobrar nada.
            Reply(invoice, message, context);
            return;
        }

        await faults.AtAsync("billing.before-charge", cancellationToken).ConfigureAwait(false);
        PaymentResult? result = null;
        try
        {
            result = await provider.ChargeAsync(message.PaymentKey, message.Total, message.Currency, cancellationToken).ConfigureAwait(false);
        }
        catch (PaymentTimeoutException) when (context.DeliveryCount < options.Value.MaxChargeAttempts)
        {
            throw; // the broker delivers again; the provider answers the same key the same way / el broker entrega de nuevo; el proveedor responde igual a la misma clave
        }
        catch (PaymentTimeoutException)
        {
            // Out of tries: the outcome is "never answered".
            // Sin más intentos: el resultado es «nunca respondió».
        }

        await faults.AtAsync("billing.after-charge", cancellationToken).ConfigureAwait(false);
        var outcome = result is null ? PaymentOutcome.TimedOut : result.Approved ? PaymentOutcome.Approved : PaymentOutcome.Declined;
        db.PaymentAttempts.Add(new PaymentAttempt
        {
            Id = Guid.NewGuid(),
            TenantId = invoice.TenantId,
            InvoiceId = invoice.Id,
            PaymentKey = message.PaymentKey,
            Delivery = context.DeliveryCount,
            Outcome = outcome,
            Detail = result?.Reason,
            At = now,
        });
        switch (outcome)
        {
            case PaymentOutcome.Approved:
                invoice.MarkPaid(await db.NextInvoiceNumberAsync(options.Value.InvoiceSeries, cancellationToken).ConfigureAwait(false), now);
                break;
            case PaymentOutcome.Declined:
                invoice.Void(result?.Reason ?? "Declined", now);
                break;
            default:
                invoice.Void("Provider timeout", now);
                break;
        }

        Reply(invoice, message, context);
    }

    private void Reply(Invoice invoice, ChargeBookingRequested message, MessageContext context)
    {
        _ = context;
        switch (invoice.Status)
        {
            case InvoiceStatus.Paid:
                FaroTelemetry.PaymentResults.Add(1, new KeyValuePair<string, object?>("result", "approved"));
                Outbox.Enqueue(db, Queues.BookingReplies, new BookingPaymentApproved(message.TenantId, message.BookingId, invoice.Id, invoice.Number!), message.TenantId, clock);
                break;
            case InvoiceStatus.Voided when invoice.VoidReason == "Provider timeout":
                FaroTelemetry.PaymentResults.Add(1, new KeyValuePair<string, object?>("result", "timed_out"));
                Outbox.Enqueue(db, Queues.BookingReplies, new BookingPaymentTimedOut(message.TenantId, message.BookingId), message.TenantId, clock);
                break;
            default:
                FaroTelemetry.PaymentResults.Add(1, new KeyValuePair<string, object?>("result", "rejected"));
                Outbox.Enqueue(db, Queues.BookingReplies, new BookingPaymentRejected(message.TenantId, message.BookingId, invoice.VoidReason ?? "Rejected"), message.TenantId, clock);
                break;
        }
    }
}

/// <summary>
/// UC-62: compensation. Gives the charge back (idempotent by the payment key) and marks the invoice refunded, or void if it never got paid; answers that it is done.
/// UC-62: compensación. Devuelve el cobro (idempotente por la clave de pago) y marca la factura reembolsada, o anulada si nunca se pagó; responde que terminó.
/// </summary>
public sealed class VoidInvoiceHandler(IBillingDb db, IPaymentProvider provider, TimeProvider clock) : IMessageHandler<VoidInvoiceRequested>
{
    public async Task HandleAsync(VoidInvoiceRequested message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.BookingId == message.BookingId, cancellationToken).ConfigureAwait(false);
        if (invoice is { Status: InvoiceStatus.Paid })
        {
            await provider.RefundAsync(message.PaymentKey, cancellationToken).ConfigureAwait(false);
            invoice.MarkRefunded(message.Reason);
        }
        else if (invoice is { Status: InvoiceStatus.Draft })
        {
            invoice.Void(message.Reason, clock.GetUtcNow());
        }

        Outbox.Enqueue(db, Queues.BookingReplies, new InvoiceVoided(message.TenantId, message.BookingId), message.TenantId, clock);
    }
}

/// <summary>UC-63: read the invoice of a booking (HTTP, synchronous). / UC-63: leer la factura de una reserva (HTTP, sincrónico).</summary>
public static class InvoiceQueries
{
    public static async Task<InvoiceDto?> FindByBookingAsync(IBillingDb db, Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(tenantId);
        var i = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.BookingId == bookingId, cancellationToken).ConfigureAwait(false);
        return i is null ? null : new InvoiceDto(i.Id, i.BookingId, i.Number, i.Status.ToString(), i.Net, i.Vat, i.Total, i.Currency.ToString(), i.CreatedAt, i.IssuedAt);
    }
}
