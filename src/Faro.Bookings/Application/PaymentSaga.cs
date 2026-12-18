using Faro.Billing.Contracts;
using Faro.Bookings.Contracts;
using Faro.Messaging;
using MediatR;

namespace Faro.Bookings.Application;

// The booking is the orchestrator of the payment saga (ADR-008): it asks Billing to charge, and decides what to do with each answer. These handlers consume
// the replies on bookings.replies through the idempotent receiver, so each runs inside one transaction that also holds the inbox mark and the outbox: a reply
// is applied once, and the booking change, the events and the next command commit together.
// La reserva es el orquestador de la saga de pago (ADR-008): pide a Facturación que cobre y decide qué hacer con cada respuesta. Estos manejadores consumen las
// respuestas de bookings.replies por el receptor idempotente, así cada uno corre en una transacción que también guarda la marca del inbox y el outbox: una
// respuesta se aplica una vez, y el cambio de la reserva, los eventos y el próximo comando se confirman juntos.

/// <summary>
/// Saga step 3, payment approved: confirm the booking (BR-10) and tell the other modules. If it can no longer be confirmed (it expired, was cancelled, someone
/// else took the space) the saga compensates: the booking is cancelled and Billing is asked to give the money back.
/// Paso 3 de la saga, pago aprobado: confirmar la reserva (BR-10) y avisar a los otros módulos. Si ya no puede confirmarse (venció, se canceló, otro tomó el
/// espacio) la saga compensa: se cancela la reserva y se pide a Facturación que devuelva el dinero.
/// </summary>
public sealed class PaymentApprovedHandler(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache, IPublisher events, TimeProvider clock)
    : IMessageHandler<BookingPaymentApproved>
{
    public async Task HandleAsync(BookingPaymentApproved message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
                var tenant = await db.FindTenantAsync(message.TenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(message.BookingId, cancellationToken).ConfigureAwait(false);
        if (booking.PaymentStatus != PaymentStatus.AwaitingPayment)
        {
            return; // a second approval (a duplicate sent under another message id) must not confirm or refund again / una segunda aprobación (un duplicado enviado con otro id de mensaje) no debe confirmar ni reembolsar de nuevo
        }

        var member = await db.FindMemberAsync(booking.MemberId.Value, cancellationToken).ConfigureAwait(false);
        await db.LockAsync(booking.SpaceId, member.Id, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        try
        {
            var ofSpace = await db.LiveBookingsOfSpaceAsync(booking.SpaceId, booking.Interval.Start.AddDays(-1), booking.Interval.End.AddDays(1), cancellationToken).ConfigureAwait(false);
            scheduler.Confirm(tenant, member, booking, ofSpace);
            booking.RecordPaid(message.InvoiceNumber);
            await AnalyticsEvents.EnqueueAsync(db, booking, AnalyticsStatus.Confirmed, clock, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await events.Publish(new BookingConfirmed(message.TenantId, booking.Id.Value, booking.MemberId.Value, booking.Price.Total, booking.Price.Currency.ToString()), cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            // Paid but not confirmable: compensate. / Pagada pero no confirmable: compensar.
            var key = booking.PaymentKey ?? Guid.Empty;
            booking.BeginRefund();
            if (booking.Status == BookingStatus.Pending)
            {
                booking.Cancel(now, $"Payment received but the booking could not be confirmed: {ex.Message}");
                await AnalyticsEvents.EnqueueAsync(db, booking, AnalyticsStatus.Cancelled, clock, cancellationToken).ConfigureAwait(false);
            }

            Outbox.Enqueue(db, Queues.BillingCommands, new VoidInvoiceRequested(message.TenantId, message.BookingId, key, ex.Code.ToString()), message.TenantId, clock);
        }

        await cache.InvalidateSpaceAsync(message.TenantId, booking.SpaceId.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Saga compensation: the provider declined, so the booking is cancelled and the space is released. Nothing was charged, so nothing is given back. / Compensación de la saga: el proveedor rechazó, así que la reserva se cancela y el espacio se libera. No se cobró nada, no hay nada que devolver.</summary>
public sealed class PaymentRejectedHandler(IBookingsDb db, IAvailabilityCache cache, IPublisher events, TimeProvider clock) : IMessageHandler<BookingPaymentRejected>
{
    public Task HandleAsync(BookingPaymentRejected message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PaymentFailure.ApplyAsync(db, cache, events, clock, message.TenantId, message.BookingId, PaymentStatus.Rejected, $"Payment rejected: {message.Reason}", cancellationToken);
    }
}

/// <summary>Saga compensation: the provider never answered; same outcome as a rejection. / Compensación de la saga: el proveedor nunca respondió; mismo resultado que un rechazo.</summary>
public sealed class PaymentTimedOutHandler(IBookingsDb db, IAvailabilityCache cache, IPublisher events, TimeProvider clock) : IMessageHandler<BookingPaymentTimedOut>
{
    public Task HandleAsync(BookingPaymentTimedOut message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PaymentFailure.ApplyAsync(db, cache, events, clock, message.TenantId, message.BookingId, PaymentStatus.TimedOut, "Payment timed out", cancellationToken);
    }
}

/// <summary>End of the compensation after a late approval: the money is back. / Fin de la compensación tras una aprobación tardía: el dinero volvió.</summary>
public sealed class InvoiceVoidedHandler(IBookingsDb db) : IMessageHandler<InvoiceVoided>
{
    public async Task HandleAsync(InvoiceVoided message, MessageContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await db.EnsureTenantAsync(message.TenantId, cancellationToken).ConfigureAwait(false);
        (await db.FindBookingAsync(message.BookingId, cancellationToken).ConfigureAwait(false)).RecordRefunded();
    }
}

internal static class PaymentFailure
{
    public static async Task ApplyAsync(
        IBookingsDb db, IAvailabilityCache cache, IPublisher events, TimeProvider clock, Guid tenantId, Guid bookingId, PaymentStatus failure, string reason, CancellationToken cancellationToken)
    {
        await db.EnsureTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(bookingId, cancellationToken).ConfigureAwait(false);
        if (booking.PaymentStatus != PaymentStatus.AwaitingPayment)
        {
            return;
        }

        var wasPending = booking.Status == BookingStatus.Pending;
        booking.RecordPaymentFailed(failure, reason, clock.GetUtcNow());
        if (wasPending)
        {
            await AnalyticsEvents.EnqueueAsync(db, booking, AnalyticsStatus.Cancelled, clock, cancellationToken).ConfigureAwait(false);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (wasPending)
        {
            await events.Publish(new BookingCancelled(tenantId, bookingId, booking.MemberId.Value, reason, 0m), cancellationToken).ConfigureAwait(false);
        }

        await cache.InvalidateSpaceAsync(tenantId, booking.SpaceId.Value, cancellationToken).ConfigureAwait(false);
    }
}
