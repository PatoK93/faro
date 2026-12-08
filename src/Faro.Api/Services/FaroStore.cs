using Faro.Api.Contracts;
using Faro.Domain;

namespace Faro.Api.Services;

/// <summary>
/// In-memory data (no database until step 6). Singleton: it must outlive each request.
/// Every read-modify-write goes through <see cref="Gate"/> so two requests cannot double book.
/// Datos en memoria (sin base hasta el paso 6). Singleton: tiene que vivir más que cada request.
/// Todo leer-modificar-escribir pasa por <see cref="Gate"/> para que dos requests no reserven doble.
/// </summary>
internal sealed class FaroStore
{
    public object Gate { get; } = new();

    public Dictionary<TenantId, Tenant> Tenants { get; } = [];

    public Dictionary<MemberId, Member> Members { get; } = [];

    public List<Booking> Bookings { get; } = [];

    /// <summary>Idempotency-Key (scoped by tenant) to the request and response first stored.</summary>
    public Dictionary<(TenantId Tenant, string Key), (CreateBookingRequest Request, BookingResponse Response)> Idempotency { get; } = [];
}
