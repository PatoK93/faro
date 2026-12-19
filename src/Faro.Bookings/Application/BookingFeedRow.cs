using Microsoft.EntityFrameworkCore;

namespace Faro.Bookings.Application;

/// <summary>
/// CQRS read model of the bookings feed (step 8, gaps; ADR-036): one narrow row per booking holding only what the listing filters and orders by.
/// The write side (the Booking aggregate) never reads it; the feed query reads it to find the page of ids, then loads those bookings by id.
/// It is projected inside the same transaction as the booking change, so it never lags.
/// Modelo de lectura CQRS del listado de reservas (paso 8, gaps; ADR-036): una fila angosta por reserva con solo lo que el listado filtra y ordena.
/// El lado de escritura (el agregado Booking) nunca la lee; la consulta del listado la lee para hallar la página de ids y luego carga esas reservas por id.
/// Se proyecta dentro de la misma transacción que el cambio de la reserva, así que nunca se atrasa.
/// </summary>
public sealed class BookingFeedRow
{
    public TenantId TenantId { get; set; }

    /// <summary>Start of the booking; it never changes after creation. / Inicio de la reserva; no cambia después de crearla.</summary>
    public DateTimeOffset Start { get; set; }

    public Guid BookingId { get; set; }

    public Guid MemberId { get; set; }

    public BookingStatus Status { get; set; }

    public bool NeedsRelocation { get; set; }
}

/// <summary>
/// Keeps <see cref="BookingFeedRow"/> in step with the bookings a save is about to write. Called by the persistence layer before the save, inside its transaction.
/// Mantiene <see cref="BookingFeedRow"/> al día con las reservas que un guardado está por escribir. La llama la capa de persistencia antes de guardar, dentro de su transacción.
/// </summary>
public static class BookingFeedProjection
{
    public static async Task ProjectAsync(DbSet<BookingFeedRow> feed, IEnumerable<(Booking Booking, bool IsNew)> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(changes);
        foreach (var (booking, isNew) in changes)
        {
            // IgnoreQueryFilters: a cross-tenant job (the sweeper) has no current tenant, and the feed filter would hide the row. The database policy (UC-222) still guards it. / IgnoreQueryFilters: un job entre tenants (el barredor) no tiene tenant actual y el filtro del listado ocultaría la fila. La política de la base (UC-222) la sigue protegiendo.
            var row = isNew ? null : await feed.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.TenantId == booking.TenantId && r.Start == booking.Interval.Start && r.BookingId == booking.Id.Value, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                feed.Add(new BookingFeedRow
                {
                    TenantId = booking.TenantId,
                    Start = booking.Interval.Start,
                    BookingId = booking.Id.Value,
                    MemberId = booking.MemberId.Value,
                    Status = booking.Status,
                    NeedsRelocation = booking.NeedsRelocation,
                });
            }
            else
            {
                row.Status = booking.Status;
                row.NeedsRelocation = booking.NeedsRelocation;
            }
        }
    }
}
