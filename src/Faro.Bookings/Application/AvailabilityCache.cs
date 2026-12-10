namespace Faro.Bookings.Application;

/// <summary>Free slots of one space, in the time zone of its location. / Franjas libres de un espacio, en la zona horaria de su sede.</summary>
public sealed record SpaceAvailability(Guid SpaceId, string SpaceName, Guid LocationId, string TimeZone, IReadOnlyList<Slot> Slots);

public sealed record Slot(DateTimeOffset Start, DateTimeOffset End);

public sealed record AvailabilityResult(DateOnly Date, int DurationMinutes, IReadOnlyList<SpaceAvailability> Spaces);

/// <summary>
/// Cache-aside port for free slots (UC-32). The cache may be stale up to 30 s and is never read to confirm or create a booking
/// (NFR-02): those always go to the database. The host provides the implementation (Redis or none).
/// Puerto cache-aside de las franjas libres (UC-32). Puede estar desactualizada hasta 30 s y nunca se lee para confirmar ni crear
/// una reserva (NFR-02): eso siempre va a la base. La implementación (Redis o ninguna) la aporta el anfitrión.
/// </summary>
public interface IAvailabilityCache
{
    Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct);

    Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct);

    /// <summary>Drops every cached day of a space (a booking was created, confirmed, cancelled or expired). / Descarta todos los días cacheados de un espacio.</summary>
    Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct);
}
