using System.Data;
using System.Text.Json;
using Faro.Billing.Contracts;
using Faro.Bookings.Contracts;
using Faro.Messaging;
using Faro.Mediation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Faro.Bookings.Application;

// Use cases of the Bookings module (UC-04 to UC-09, UC-30): one request, one handler. Booking creation and confirmation run in a
// SERIALIZABLE transaction that first locks the space row (ADR-002), so concurrent requests for one space queue up and exactly one
// wins (UC-30). Confirming and cancelling publish an event once the data is saved; the other modules react to it (UC-52).
// Casos de uso del módulo Reservas (UC-04 a UC-09, UC-30): una solicitud, un manejador. Crear y confirmar una reserva corren en
// una transacción SERIALIZABLE que primero bloquea la fila del espacio (ADR-002): los pedidos concurrentes al mismo espacio hacen
// cola y gana exactamente uno (UC-30). Confirmar y cancelar publican un evento una vez guardado; los otros módulos reaccionan (UC-52).

public sealed record GetAvailabilityQuery(Guid TenantId, Guid? SpaceId, SpaceType? Type, DateOnly Date, int DurationMinutes) : IRequest<AvailabilityResult>;

public sealed class GetAvailabilityHandler(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache) : IRequestHandler<GetAvailabilityQuery, AvailabilityResult>
{
    public async Task<AvailabilityResult> Handle(GetAvailabilityQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if ((request.SpaceId is null) == (request.Type is null))
        {
            throw new RequestValidationException("Give exactly one of spaceId or type.");
        }

        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var spaces = request.SpaceId is { } id
            ? [tenant.GetSpace(new SpaceId(id))]
            : tenant.Spaces
                .Where(sp => sp.Type == request.Type
                    && sp.Status == SpaceStatus.Active
                    && tenant.GetLocation(sp.LocationId).Status == LocationStatus.Active)
                .ToList();

        var duration = TimeSpan.FromMinutes(request.DurationMinutes);
        var result = new List<SpaceAvailability>();
        foreach (var space in spaces)
        {
            if (await cache.GetAsync(request.TenantId, space.Id.Value, request.Date, request.DurationMinutes, cancellationToken).ConfigureAwait(false) is { } hit)
            {
                result.Add(hit);
                continue;
            }

            var zone = tenant.GetLocation(space.LocationId).TimeZone;
            var window = new DateTimeOffset(request.Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var booked = await db.LiveBookingsOfSpaceAsync(space.Id, window.AddDays(-1), window.AddDays(2), cancellationToken).ConfigureAwait(false);
            var slots = scheduler.FreeSlots(tenant, space.Id, request.Date, duration, booked)
                .Select(i => new Slot(TimeZoneInfo.ConvertTime(i.Start, zone), TimeZoneInfo.ConvertTime(i.End, zone)))
                .ToList();
            var fresh = new SpaceAvailability(space.Id.Value, space.Name, space.LocationId.Value, zone.Id, slots);
            await cache.SetAsync(request.TenantId, space.Id.Value, request.Date, request.DurationMinutes, fresh, cancellationToken).ConfigureAwait(false);
            result.Add(fresh);
        }

        return new AvailabilityResult(request.Date, request.DurationMinutes, result);
    }
}

public sealed record CreateBookingCommand(
    Guid TenantId, Guid MemberId, Guid SpaceId, DateTimeOffset Start, DateTimeOffset End, int Attendees, string? PromoCode, string? IdempotencyKey) : IRequest<CreateBookingResult>;

/// <summary>The booking and whether it is the replay of an earlier request with the same Idempotency-Key. / La reserva y si es la repetición de un pedido anterior con la misma Idempotency-Key.</summary>
public sealed record CreateBookingResult(Booking Booking, bool Replayed);

public sealed partial class CreateBookingHandler(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache, ILogger<CreateBookingHandler> logger)
    : IRequestHandler<CreateBookingCommand, CreateBookingResult>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // What identifies "the same request" for an Idempotency-Key. / Lo que identifica «el mismo pedido» para una Idempotency-Key.
    private sealed record Fingerprint(Guid MemberId, Guid SpaceId, DateTimeOffset Start, DateTimeOffset End, int Attendees, string? PromoCode);

    public async Task<CreateBookingResult> Handle(CreateBookingCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var print = new Fingerprint(request.MemberId, request.SpaceId, request.Start, request.End, request.Attendees, request.PromoCode);
        return await db.RetryOnDeadlockAsync(logger, async () =>
        {
            var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
            if (await ReplayAsync(print, request.IdempotencyKey, cancellationToken).ConfigureAwait(false) is { } replay)
            {
                return new CreateBookingResult(replay, true);
            }

            var member = await db.FindMemberAsync(request.MemberId, cancellationToken).ConfigureAwait(false);
            var interval = new TimeInterval(request.Start, request.End);
            var spaceId = new SpaceId(request.SpaceId);

            using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            await db.LockAsync(spaceId, member.Id, cancellationToken).ConfigureAwait(false);

            // Re-check inside the lock: a concurrent request with the same key may have committed while we waited.
            // Volver a chequear dentro del bloqueo: un pedido concurrente con la misma clave pudo confirmar mientras esperábamos.
            if (await ReplayAsync(print, request.IdempotencyKey, cancellationToken).ConfigureAwait(false) is { } late)
            {
                return new CreateBookingResult(late, true);
            }

            var ofSpace = await db.LiveBookingsOfSpaceAsync(spaceId, interval.Start.AddDays(-1), interval.End.AddDays(1), cancellationToken).ConfigureAwait(false);
            var ofMember = await db.Bookings.AsNoTracking()
                .Where(b => b.MemberId == member.Id && b.Interval.Start > interval.Start.AddDays(-35) && b.Interval.Start < interval.Start.AddDays(35))
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            var booking = scheduler.Create(tenant, member, new BookingRequest(spaceId, interval, request.Attendees, request.PromoCode), ofSpace, ofMember);
            db.Bookings.Add(booking);
            FaroTelemetry.BookingsCreated.Add(1);
            if (request.IdempotencyKey is not null)
            {
                db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    TenantId = tenant.Id,
                    Key = request.IdempotencyKey,
                    RequestJson = JsonSerializer.Serialize(print, Json),
                    ResponseJson = JsonSerializer.Serialize(new { id = booking.Id.Value }, Json),
                });
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            await cache.InvalidateSpaceAsync(request.TenantId, request.SpaceId, cancellationToken).ConfigureAwait(false);
            LogCreated(logger, booking.Id.Value, tenant.Id.Value);
            return new CreateBookingResult(booking, false);
        }).ConfigureAwait(false);
    }

    private async Task<Booking?> ReplayAsync(Fingerprint print, string? key, CancellationToken ct)
    {
        if (key is null)
        {
            return null;
        }

        var first = await db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, ct).ConfigureAwait(false);
        if (first is null)
        {
            return null;
        }

        if (JsonSerializer.Deserialize<Fingerprint>(first.RequestJson, Json) != print)
        {
            throw new IdempotencyKeyReuseException("This Idempotency-Key was already used with a different request.");
        }

        // The stored answer names the booking; it is read back as it stands now. / La respuesta guardada nombra la reserva; se lee como está ahora.
        using var doc = JsonDocument.Parse(first.ResponseJson);
        return await db.FindBookingAsync(doc.RootElement.GetProperty("id").GetGuid(), ct).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} created for tenant {TenantId}")]
    private static partial void LogCreated(ILogger logger, Guid bookingId, Guid tenantId);
}

public sealed record GetBookingQuery(Guid TenantId, Guid BookingId) : IRequest<Booking>;

public sealed class GetBookingHandler(IBookingsDb db) : IRequestHandler<GetBookingQuery, Booking>
{
    public async Task<Booking> Handle(GetBookingQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        return await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record ListBookingsQuery(
    Guid TenantId, Guid? MemberId, BookingStatus? Status, DateTimeOffset? From, DateTimeOffset? To, int Page, int PageSize, bool? NeedsRelocation = null) : IRequest<PagedItems<Booking>>;

public sealed class ListBookingsHandler(IBookingsDb db) : IRequestHandler<ListBookingsQuery, PagedItems<Booking>>
{
    public async Task<PagedItems<Booking>> Handle(ListBookingsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.From is { } f && request.To is { } t && t <= f)
        {
            throw new RequestValidationException("'to' must be after 'from'.");
        }

        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var query = db.Bookings.AsNoTracking().Where(b =>
            (request.MemberId == null || b.MemberId == new MemberId(request.MemberId.Value))
            && (request.Status == null || b.Status == request.Status)
            && (request.From == null || b.Interval.Start >= request.From)
            && (request.To == null || b.Interval.Start < request.To)
            && (request.NeedsRelocation == null || b.NeedsRelocation == request.NeedsRelocation));
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderBy(b => b.Interval.Start).ThenBy(b => b.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PagedItems<Booking>(items, total);
    }
}

/// <summary>
/// UC-60 (saga step 1): confirming a booking no longer confirms it. It checks that it could be confirmed (BR-10), marks it AwaitingPayment and puts a charge
/// request in the outbox, all in one transaction (ADR-008). The booking becomes Confirmed only when Billing answers approved (see <see cref="PaymentApprovedHandler"/>).
/// UC-60 (paso 1 de la saga): confirmar una reserva ya no la confirma. Verifica que podría confirmarse (BR-10), la marca esperando pago y deja un pedido de
/// cobro en el outbox, todo en una transacción (ADR-008). La reserva pasa a Confirmada solo cuando Facturación responde aprobado (ver <see cref="PaymentApprovedHandler"/>).
/// </summary>
public sealed record ConfirmBookingCommand(Guid TenantId, Guid BookingId) : IRequest<Booking>;

public sealed class ConfirmBookingHandler(IBookingsDb db, BookingScheduler scheduler, TimeProvider clock, ILogger<ConfirmBookingHandler> logger)
    : IRequestHandler<ConfirmBookingCommand, Booking>
{
    public async Task<Booking> Handle(ConfirmBookingCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await db.RetryOnDeadlockAsync(logger, async () =>
        {
            var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
            var found = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
            var member = await db.FindMemberAsync(found.MemberId.Value, cancellationToken).ConfigureAwait(false);

            using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            await db.LockAsync(found.SpaceId, member.Id, cancellationToken).ConfigureAwait(false);
            var ofSpace = await db.LiveBookingsOfSpaceAsync(found.SpaceId, found.Interval.Start.AddDays(-1), found.Interval.End.AddDays(1), cancellationToken).ConfigureAwait(false);
            scheduler.EnsureConfirmable(tenant, member, found, ofSpace);
            if (found.RequestPayment(clock.GetUtcNow()))
            {
                var price = found.Price;
                Outbox.Enqueue(
                    db,
                    Queues.BillingCommands,
                    new ChargeBookingRequested(request.TenantId, found.Id.Value, found.MemberId.Value, price.NetAmount, price.VatAmount, price.Total, price.Currency.ToString(), found.PaymentKey!.Value),
                    request.TenantId,
                    clock);
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return found;
        }).ConfigureAwait(false);
    }
}

public sealed record CheckInBookingCommand(Guid TenantId, Guid BookingId) : IRequest<Booking>;

public sealed class CheckInBookingHandler(IBookingsDb db, TimeProvider clock) : IRequestHandler<CheckInBookingCommand, Booking>
{
    public async Task<Booking> Handle(CheckInBookingCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        booking.CheckIn(clock.GetUtcNow());
        await AnalyticsEvents.EnqueueAsync(db, booking, AnalyticsStatus.CheckedIn, clock, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return booking;
    }
}

public sealed record CancelBookingCommand(Guid TenantId, Guid BookingId, string Reason, CancelInitiator Initiator) : IRequest<Booking>;

public sealed class CancelBookingHandler(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache, IPublisher events, TimeProvider clock)
    : IRequestHandler<CancelBookingCommand, Booking>
{
    public async Task<Booking> Handle(CancelBookingCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        var member = await db.FindMemberAsync(booking.MemberId.Value, cancellationToken).ConfigureAwait(false);
        scheduler.Cancel(tenant, member, booking, request.Reason, request.Initiator);
        if (booking.PaymentStatus == PaymentStatus.Paid && booking.Refund is { Amount: > 0 } refund)
        {
            // BR-52: a cancellation with a refund asks Billing for a credit note linked to the invoice; it travels with the cancellation (same save). / BR-52: una cancelación con reembolso le pide a Facturación una nota de crédito vinculada a la factura; viaja con la cancelación (mismo guardado).
            Outbox.Enqueue(db, Queues.BillingCommands, new CreditNoteRequested(request.TenantId, booking.Id.Value, refund.Amount, request.Reason), request.TenantId, clock);
        }

        await AnalyticsEvents.EnqueueAsync(db, booking, AnalyticsStatus.Cancelled, clock, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(request.TenantId, booking.SpaceId.Value, cancellationToken).ConfigureAwait(false);
        await DomainEventDispatcher.DispatchAsync(booking, events, cancellationToken).ConfigureAwait(false);
        return booking;
    }
}

public sealed record PreviewRefundQuery(Guid TenantId, Guid BookingId, CancelInitiator Initiator) : IRequest<RefundDecision>;

public sealed class PreviewRefundHandler(IBookingsDb db, BookingScheduler scheduler) : IRequestHandler<PreviewRefundQuery, RefundDecision>
{
    public async Task<RefundDecision> Handle(PreviewRefundQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        var member = await db.FindMemberAsync(booking.MemberId.Value, cancellationToken).ConfigureAwait(false);
        return scheduler.QuoteRefund(tenant, member, booking, request.Initiator);
    }
}

public sealed record SweepResult(int Expired, int NoShows);

public sealed record SweepOverdueCommand : IRequest<SweepResult>;

/// <summary>
/// Expires overdue Pending bookings (BR-09) and marks missed ones No-show (BR-11), across ALL tenants: it is the one
/// place that opts out of the tenant filter on purpose.
/// Vence las Pendientes vencidas (BR-09) y marca No-show las perdidas (BR-11), en TODOS los tenants: es el único
/// lugar que se salta el filtro de tenant a propósito.
/// </summary>
public sealed class SweepOverdueHandler(IBookingsDb db, BookingScheduler scheduler, TimeProvider clock, IAvailabilityCache cache)
    : IRequestHandler<SweepOverdueCommand, SweepResult>
{
    public async Task<SweepResult> Handle(SweepOverdueCommand request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        db.UseCrossTenant();
        var overdue = await db.Bookings.IgnoreQueryFilters().Where(b => b.Status == BookingStatus.Pending && b.ExpiresAt <= now).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var b in overdue)
        {
            b.Expire(now);
            await AnalyticsEvents.EnqueueAsync(db, b, AnalyticsStatus.Expired, clock, cancellationToken).ConfigureAwait(false);
        }

        var missed = await db.Bookings.IgnoreQueryFilters()
            .Where(b => b.Status == BookingStatus.Confirmed && b.Interval.Start < now.AddMinutes(-30))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var b in missed)
        {
            var tenant = await db.Tenants.IgnoreQueryFilters().FirstAsync(t => t.Id == b.TenantId, cancellationToken).ConfigureAwait(false);
            var member = await db.Members.IgnoreQueryFilters().FirstAsync(m => m.Id == b.MemberId, cancellationToken).ConfigureAwait(false);
            scheduler.MarkNoShow(tenant, member, b);
            await AnalyticsEvents.EnqueueAsync(db, b, AnalyticsStatus.NoShow, clock, cancellationToken).ConfigureAwait(false);
        }

        if (overdue.Count > 0 || missed.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            foreach (var b in overdue.Concat(missed).DistinctBy(x => (x.TenantId, x.SpaceId)))
            {
                await cache.InvalidateSpaceAsync(b.TenantId.Value, b.SpaceId.Value, cancellationToken).ConfigureAwait(false);
            }
        }

        return new SweepResult(overdue.Count, missed.Count);
    }
}
