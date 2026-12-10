using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Faro.Bookings.Application;

internal static partial class BookingSupport
{
    private static readonly BookingStatus[] LiveStatuses = [BookingStatus.Pending, BookingStatus.Confirmed, BookingStatus.CheckedIn];

    public static async Task<Booking> FindBookingAsync(this IBookingsDb db, Guid id, CancellationToken ct) =>
        await db.Bookings.FirstOrDefaultAsync(b => b.Id == new BookingId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Booking", id);

    public static async Task<List<Booking>> LiveBookingsOfSpaceAsync(this IBookingsDb db, SpaceId spaceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.SpaceId == spaceId && LiveStatuses.Contains(b.Status) && b.Interval.End > from && b.Interval.Start < to)
            .ToListAsync(ct).ConfigureAwait(false);

    /// <summary>
    /// A deadlock victim is safe to retry: its transaction was rolled back whole. Locks are always taken in the same order, which is
    /// what keeps this loop from ever spinning (docs/queries.md, section 7).
    /// A la víctima de un deadlock se la puede reintentar: su transacción se revirtió entera. Los bloqueos se toman siempre en el
    /// mismo orden, lo que evita que este ciclo gire (docs/queries.md, sección 7).
    /// </summary>
    public static async Task<T> RetryOnDeadlockAsync<T>(this IBookingsDb db, ILogger logger, Func<Task<T>> work)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await work().ConfigureAwait(false);
            }
            catch (Exception ex) when (db.IsDeadlock(ex) && attempt < 3)
            {
                db.ChangeTracker.Clear();
                LogDeadlock(logger, attempt);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deadlock victim on attempt {Attempt}; retrying the whole transaction")]
    private static partial void LogDeadlock(ILogger logger, int attempt);
}
