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

        await InvoiceSettlement.ChargeAsync(db, provider, faults, options.Value, invoice, message.PaymentKey, context, now, cancellationToken).ConfigureAwait(false);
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
/// The charge itself, shared by the booking invoice (UC-60) and the monthly fee (UC-214): asks the provider with the idempotency key, keeps the attempt as evidence (BR-53)
/// and settles the invoice: approved gets the next number (BR-51), declined or never answered is voided. A timeout is thrown again while tries remain so the broker delivers again.
/// El cobro en sí, compartido por la factura de reserva (UC-60) y la cuota mensual (UC-214): consulta al proveedor con la clave de idempotencia, guarda el intento como evidencia (BR-53)
/// y liquida la factura: aprobado recibe el próximo número (BR-51), rechazado o sin respuesta se anula. Un timeout se relanza mientras queden intentos para que el broker entregue de nuevo.
/// </summary>
internal static class InvoiceSettlement
{
    public static async Task<PaymentOutcome> ChargeAsync(
        IBillingDb db, IPaymentProvider provider, IFaultInjector faults, BillingOptions options, Invoice invoice, Guid paymentKey, MessageContext context, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await faults.AtAsync("billing.before-charge", cancellationToken).ConfigureAwait(false);
        PaymentResult? result = null;
        try
        {
            result = await provider.ChargeAsync(paymentKey, invoice.Total, invoice.Currency.ToString(), cancellationToken).ConfigureAwait(false);
        }
        catch (PaymentTimeoutException) when (context.DeliveryCount < options.MaxChargeAttempts)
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
            PaymentKey = paymentKey,
            Delivery = context.DeliveryCount,
            Outcome = outcome,
            Detail = result?.Reason,
            At = now,
        });
        switch (outcome)
        {
            case PaymentOutcome.Approved:
                invoice.MarkPaid(await db.NextInvoiceNumberAsync(options.InvoiceSeries, cancellationToken).ConfigureAwait(false), now);
                break;
            case PaymentOutcome.Declined:
                invoice.Void(result?.Reason ?? "Declined", now);
                break;
            default:
                invoice.Void("Provider timeout", now);
                break;
        }

        return outcome;
    }
}

/// <summary>
/// UC-214: bills the monthly fee of a plan (BR-58). One invoice per (tenant, member, period): a repeated request, from a rerun of the job or a redelivery, finds the invoice and charges nothing.
/// UC-214: factura la cuota mensual de un plan (BR-58). Una factura por (tenant, miembro, período): un pedido repetido, por una nueva corrida del trabajo o una reentrega, encuentra la factura y no cobra nada.
/// </summary>
public sealed class ChargeMonthlyFeeHandler(IBillingDb db, IPaymentProvider provider, IFaultInjector faults, IOptions<BillingOptions> options, TimeProvider clock)
    : IMessageHandler<ChargeMonthlyFeeRequested>
{
    public async Task HandleAsync(ChargeMonthlyFeeRequested message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.MemberId == message.MemberId && i.Period == message.Period, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            invoice = Invoice.DraftMonthlyFee(new TenantId(message.TenantId), message.MemberId, message.Period, message.PaymentKey, message.Net, message.Vat, message.Total, Enum.Parse<Currency>(message.Currency), now);
            db.Invoices.Add(invoice);
        }

        if (invoice.Status == InvoiceStatus.Voided && message.PaymentKey != invoice.PaymentKey)
        {
            invoice.ReopenForRetry(message.PaymentKey); // a retry (UC-216): a new key, a new charge / un reintento (UC-216): clave nueva, cobro nuevo
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            return; // already settled, or a repeated message of an attempt already made: say nothing, charge nothing / ya liquidada, o mensaje repetido de un intento ya hecho: no decir nada, no cobrar nada
        }

        var outcome = await InvoiceSettlement.ChargeAsync(db, provider, faults, options.Value, invoice, message.PaymentKey, context, now, cancellationToken).ConfigureAwait(false);
        FaroTelemetry.PaymentResults.Add(1, new KeyValuePair<string, object?>("result", outcome == PaymentOutcome.Approved ? "approved" : outcome == PaymentOutcome.Declined ? "rejected" : "timed_out"));
    }
}

/// <summary>What happened to a retry request (UC-216). / Qué pasó con un pedido de reintento (UC-216).</summary>
public enum RetryResult
{
    Requested,
    NotFound,
    NotRetryable,
}

/// <summary>UC-215: read the monthly fee invoices of a period (HTTP, synchronous). / UC-215: leer las facturas de cuota mensual de un período (HTTP, sincrónico).</summary>
public static class MonthlyInvoiceQueries
{
    public static async Task<IReadOnlyList<MonthlyInvoiceDto>> ListAsync(IBillingDb db, Guid tenantId, string period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(tenantId);
        var items = await db.Invoices.AsNoTracking().Where(i => i.Kind == InvoiceKind.MonthlyFee && i.Period == period).OrderBy(i => i.CreatedAt).ThenBy(i => i.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. items.Select(i => new MonthlyInvoiceDto(i.Id, i.MemberId!.Value, i.Period!, i.Number, i.Status.ToString(), i.Net, i.Vat, i.Total, i.Currency.ToString(), i.CreatedAt, i.IssuedAt, i.VoidReason))];
    }
}

/// <summary>
/// UC-216: asks to charge a rejected monthly fee again. The request goes to Billing's own command queue through the outbox, so the retry runs like the first charge (same handler, same provider, same numbering)
/// and a double click makes the same key, which charges once (BR-54).
/// UC-216: pide cobrar de nuevo una cuota mensual rechazada. El pedido va a la cola de comandos de Facturación por el outbox, así el reintento corre como el primer cobro (mismo manejador, mismo proveedor, misma numeración)
/// y un doble clic produce la misma clave, que cobra una vez (BR-54).
/// </summary>
public static class MonthlyInvoiceCommands
{
    public static async Task<RetryResult> RetryAsync(IBillingDb db, Guid tenantId, Guid invoiceId, TimeProvider clock, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(tenantId);
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId && i.Kind == InvoiceKind.MonthlyFee, cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return RetryResult.NotFound;
        }

        if (invoice.Status != InvoiceStatus.Voided)
        {
            return RetryResult.NotRetryable;
        }

        var attempts = await db.PaymentAttempts.Where(a => a.InvoiceId == invoice.Id).Select(a => a.PaymentKey).Distinct().CountAsync(cancellationToken).ConfigureAwait(false);
        var key = MonthlyFeeKeys.PaymentKey(tenantId, invoice.MemberId!.Value, invoice.Period!, attempts + 1);
        Outbox.Enqueue(
            db,
            Queues.BillingCommands,
            new ChargeMonthlyFeeRequested(tenantId, invoice.MemberId.Value, Guid.Empty, invoice.Period!, invoice.Net, invoice.Vat, invoice.Total, invoice.Currency.ToString(), key),
            tenantId,
            clock);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return RetryResult.Requested;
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

/// <summary>
/// UC-227 (BR-52): issues the credit note of a cancelled booking that had a refund. Idempotent: a repeated request for the same booking answers with the note already issued and takes no number.
/// UC-227 (BR-52): emite la nota de crédito de una reserva cancelada con reembolso. Idempotente: un pedido repetido de la misma reserva responde con la nota ya emitida y no toma número.
/// </summary>
public sealed class IssueCreditNoteHandler(IBillingDb db, IOptions<BillingOptions> options, TimeProvider clock) : IMessageHandler<CreditNoteRequested>
{
    public async Task HandleAsync(CreditNoteRequested message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(context);
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.BookingId == message.BookingId, cancellationToken).ConfigureAwait(false);
        if (invoice is null || await db.CreditNotes.AnyAsync(c => c.InvoiceId == invoice.Id, cancellationToken).ConfigureAwait(false))
        {
            return; // nothing to offset, or already offset: a repeated message changes nothing / nada que compensar, o ya compensada: un mensaje repetido no cambia nada
        }

        var number = await db.NextInvoiceNumberAsync(options.Value.CreditNoteSeries, cancellationToken).ConfigureAwait(false);
        db.CreditNotes.Add(CreditNote.Issue(invoice, message.RefundAmount, number, message.Reason, clock.GetUtcNow()));
    }
}

/// <summary>UC-227: read the credit note of a booking (HTTP, synchronous). / UC-227: leer la nota de crédito de una reserva (HTTP, sincrónico).</summary>
public static class CreditNoteQueries
{
    public static async Task<CreditNoteDto?> FindByBookingAsync(IBillingDb db, Guid tenantId, Guid bookingId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.UseTenant(tenantId);
        var c = await db.CreditNotes.AsNoTracking().FirstOrDefaultAsync(x => x.BookingId == bookingId, cancellationToken).ConfigureAwait(false);
        if (c is null)
        {
            return null;
        }

        var invoice = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == c.InvoiceId, cancellationToken).ConfigureAwait(false);
        return new CreditNoteDto(c.Id, c.InvoiceId, c.BookingId, c.Number, invoice.Number ?? "", c.Net, c.Vat, c.Total, c.Currency.ToString(), c.Reason, c.IssuedAt);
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
        return i is null ? null : new InvoiceDto(i.Id, i.BookingId!.Value, i.Number, i.Status.ToString(), i.Net, i.Vat, i.Total, i.Currency.ToString(), i.CreatedAt, i.IssuedAt);
    }
}
