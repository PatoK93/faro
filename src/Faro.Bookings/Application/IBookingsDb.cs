using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Faro.Bookings.Application;

/// <summary>
/// Database port of the Bookings module. It extends the Tenants port because a booking is always checked against the catalog
/// (Bookings depends on Tenants, never the other way round). The SQL-specific parts (locks, deadlock detection) live behind it.
/// Puerto de base de datos del módulo Reservas. Extiende el de Tenants porque una reserva siempre se valida contra el catálogo
/// (Reservas depende de Tenants, nunca al revés). Lo específico de SQL (bloqueos, detección de deadlock) queda detrás.
/// </summary>
public interface IBookingsDb : ITenantsDb, IMessagingDb
{
    DbSet<Booking> Bookings { get; }

    DbSet<IdempotencyRecord> IdempotencyRecords { get; }

    /// <summary>Read model of the bookings feed (ADR-036). / Modelo de lectura del listado de reservas (ADR-036).</summary>
    DbSet<BookingFeedRow> BookingFeed { get; }

    // Both ports declare it; one implementation answers both. / Ambos puertos lo declaran; una implementación responde a los dos.
    new Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    ChangeTracker ChangeTracker { get; }

    /// <summary>
    /// Takes update locks held until the transaction ends. Always space first, then member: a fixed order cannot deadlock (ADR-002).
    /// Toma bloqueos de actualización retenidos hasta que termina la transacción. Siempre espacio y luego miembro: un orden fijo no genera deadlock (ADR-002).
    /// </summary>
    Task LockAsync(SpaceId spaceId, MemberId memberId, CancellationToken cancellationToken);

    /// <summary>A deadlock victim was rolled back whole and is safe to retry. / La víctima de un deadlock se revirtió entera y se puede reintentar.</summary>
    bool IsDeadlock(Exception exception);
}

/// <summary>Response stored for an Idempotency-Key, scoped by tenant. / Respuesta guardada por una Idempotency-Key, acotada por tenant.</summary>
public sealed class IdempotencyRecord
{
    public TenantId TenantId { get; set; }

    public string Key { get; set; } = "";

    public string RequestJson { get; set; } = "";

    public string ResponseJson { get; set; } = "";
}
