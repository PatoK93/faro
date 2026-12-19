using System.Globalization;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Faro.Bookings.Application;

/// <summary>
/// UC-218 (gaps step 5): bookings by keyset cursor, ordered by start then id, so a deep slice costs the same as the first one and a new booking never shifts a slice.
/// The cursor is opaque (base64url of the start ticks and the id of the last item).
/// UC-218 (gaps, paso 5): reservas por cursor keyset, ordenadas por inicio y luego id; una porción profunda cuesta lo mismo que la primera y una reserva nueva no corre
/// las porciones. El cursor es opaco (base64url de los ticks de inicio y el id del último ítem).
/// </summary>
public sealed record ListBookingsFeedQuery(
    Guid TenantId, Guid? MemberId, BookingStatus? Status, DateTimeOffset? From, DateTimeOffset? To, int Limit, string? Cursor, bool? NeedsRelocation = null) : IRequest<CursorItems<Booking>>;

public sealed class ListBookingsFeedHandler(IBookingsDb db) : IRequestHandler<ListBookingsFeedQuery, CursorItems<Booking>>
{
    public async Task<CursorItems<Booking>> Handle(ListBookingsFeedQuery request, CancellationToken cancellationToken)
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
        // SQL Server cannot compare the booking id with > through EF's id converter, so the order is (start, id) done in two steps: SQL orders by start only, and the groups of
        // bookings that share a start (at most one per space) are completed and ordered by id in memory. Rows of a truncated last group are never lost: the whole group is read.
        // SQL Server no puede comparar el id de la reserva con > por el conversor de ids de EF, así que el orden (inicio, id) va en dos pasos: SQL ordena solo por inicio y los grupos
        // de reservas con el mismo inicio (a lo sumo una por espacio) se completan y ordenan por id en memoria. Un último grupo truncado nunca pierde filas: se lee entero.
        var rows = new List<Booking>();
        (DateTimeOffset Start, Guid Id)? after = request.Cursor is null ? null : BookingCursor.Decode(request.Cursor);
        if (after is { } c)
        {
            rows.AddRange((await query.Where(b => b.Interval.Start == c.Start).ToListAsync(cancellationToken).ConfigureAwait(false))
                .Where(b => SqlOrderKey.Of(b.Id.Value).CompareTo(SqlOrderKey.Of(c.Id)) > 0).OrderBy(b => SqlOrderKey.Of(b.Id.Value)));
            query = query.Where(b => b.Interval.Start > c.Start);
        }

        var later = await query.OrderBy(b => b.Interval.Start).Take(request.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (later.Count > request.Limit)
        {
            var edge = later[^1].Interval.Start;
            later = [.. later.Where(b => b.Interval.Start != edge), .. await query.Where(b => b.Interval.Start == edge).ToListAsync(cancellationToken).ConfigureAwait(false)];
        }

        rows.AddRange(later.OrderBy(b => b.Interval.Start).ThenBy(b => SqlOrderKey.Of(b.Id.Value)));
        rows = rows.Count > request.Limit + 1 ? rows[..(request.Limit + 1)] : rows;
        var more = rows.Count > request.Limit;
        var items = more ? rows[..request.Limit] : rows;
        return new CursorItems<Booking>(items, more ? BookingCursor.Encode(items[^1]) : null);
    }
}

/// <summary>
/// The order of ties is the one SQL Server gives to uniqueidentifier (SqlGuid), not Guid.CompareTo, so the cursor and the page listing (ORDER BY start, id) agree on every row.
/// El orden de los empates es el que SQL Server da a uniqueidentifier (SqlGuid), no Guid.CompareTo, así el cursor y el listado por páginas (ORDER BY inicio, id) coinciden en cada fila.
/// </summary>
internal static class SqlOrderKey
{
    public static System.Data.SqlTypes.SqlGuid Of(Guid id) => new(id);
}

/// <summary>Opaque cursor of a booking listing. / Cursor opaco de un listado de reservas.</summary>
internal static class BookingCursor
{
    public static string Encode(Booking last) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{last.Interval.Start.UtcTicks}.{last.Id.Value:N}")).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static (DateTimeOffset Start, Guid Id) Decode(string cursor)
    {
        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded = padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split('.');
            return (new DateTimeOffset(long.Parse(parts[0], CultureInfo.InvariantCulture), TimeSpan.Zero), Guid.ParseExact(parts[1], "N"));
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
        {
            throw new RequestValidationException("The cursor is not valid.");
        }
    }
}
