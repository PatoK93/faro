using System.Data;
using Faro.Mediation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Faro.Bookings.Application;

// Relocation of bookings when a space goes into maintenance (BR-07, BR-57; UC-211 to UC-213). Tenants publishes SpaceMaintenanceChanged and never calls
// Bookings; Bookings marks its own bookings. The operator then moves each marked booking to another space or cancels it as Maintenance (full refund, BR-33).
// Reubicación de reservas cuando un espacio entra en mantenimiento (BR-07, BR-57; UC-211 a UC-213). Tenants publica SpaceMaintenanceChanged y nunca llama a
// Reservas; Reservas marca las suyas. Después el operador mueve cada reserva marcada a otro espacio o la cancela como Mantenimiento (reembolso total, BR-33).

/// <summary>
/// UC-211: maintenance starts, so every live booking of the space that has not started is marked for relocation; maintenance ends, so the marks are cleared.
/// UC-211: empieza el mantenimiento, así que toda reserva viva del espacio que no empezó se marca para reubicar; termina, así que se limpian las marcas.
/// </summary>
public sealed class FlagBookingsOnMaintenance(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache)
    : INotificationHandler<SpaceMaintenanceChanged>
{
    private static readonly BookingStatus[] Live = [BookingStatus.Pending, BookingStatus.Confirmed];

    public async Task Handle(SpaceMaintenanceChanged notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);
        await db.EnsureTenantAsync(notification.TenantId, cancellationToken).ConfigureAwait(false);
        var spaceId = new SpaceId(notification.SpaceId);
        if (notification.Started)
        {
            var live = await db.Bookings.Where(b => b.SpaceId == spaceId && Live.Contains(b.Status)).ToListAsync(cancellationToken).ConfigureAwait(false);
            scheduler.FlagForRelocation(live);
        }
        else
        {
            foreach (var b in await db.Bookings.Where(b => b.SpaceId == spaceId && b.NeedsRelocation).ToListAsync(cancellationToken).ConfigureAwait(false))
            {
                b.ClearRelocationFlag();
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(notification.TenantId, notification.SpaceId, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>UC-212: spaces where a booking marked for relocation could go. / UC-212: espacios a donde podría ir una reserva marcada para reubicar.</summary>
public sealed record RelocationOptionsQuery(Guid TenantId, Guid BookingId) : IRequest<IReadOnlyList<Space>>;

public sealed class RelocationOptionsHandler(IBookingsDb db, BookingScheduler scheduler) : IRequestHandler<RelocationOptionsQuery, IReadOnlyList<Space>>
{
    public async Task<IReadOnlyList<Space>> Handle(RelocationOptionsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var booking = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        var ofSpaces = await db.Bookings.AsNoTracking()
            .Where(b => b.SpaceId != booking.SpaceId && b.Interval.End > booking.Interval.Start.AddDays(-1) && b.Interval.Start < booking.Interval.End.AddDays(1))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return scheduler.RelocationOptions(tenant, booking, ofSpaces);
    }
}

/// <summary>UC-213: moves a booking to another space (BR-57). / UC-213: mueve una reserva a otro espacio (BR-57).</summary>
public sealed record RelocateBookingCommand(Guid TenantId, Guid BookingId, Guid TargetSpaceId) : IRequest<Booking>;

public sealed class RelocateBookingHandler(IBookingsDb db, BookingScheduler scheduler, IAvailabilityCache cache, ILogger<RelocateBookingHandler> logger)
    : IRequestHandler<RelocateBookingCommand, Booking>
{
    public async Task<Booking> Handle(RelocateBookingCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var origin = Guid.Empty;
        var booking = await db.RetryOnDeadlockAsync(logger, async () =>
        {
            var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
            var found = await db.FindBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
            origin = found.SpaceId.Value;
            var target = new SpaceId(request.TargetSpaceId);

            // Same lock order as everywhere (space, then member, ADR-002): the target space is the one whose free time is checked. / Mismo orden de bloqueo de siempre (espacio y luego miembro, ADR-002): el espacio destino es el que se chequea.
            using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
            await db.LockAsync(target, found.MemberId, cancellationToken).ConfigureAwait(false);
            var ofTarget = await db.LiveBookingsOfSpaceAsync(target, found.Interval.Start.AddDays(-1), found.Interval.End.AddDays(1), cancellationToken).ConfigureAwait(false);
            scheduler.Relocate(tenant, found, target, ofTarget);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return found;
        }).ConfigureAwait(false);

        // Both spaces changed: the target lost the slot, the origin got it back. / Los dos espacios cambiaron: el destino perdió la franja, el origen la recuperó.
        await cache.InvalidateSpaceAsync(request.TenantId, request.TargetSpaceId, cancellationToken).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(request.TenantId, origin, cancellationToken).ConfigureAwait(false);
        return booking;
    }
}
