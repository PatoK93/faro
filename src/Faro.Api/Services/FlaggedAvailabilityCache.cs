using Faro.Bookings.Application;
using Microsoft.FeatureManagement;

namespace Faro.Api.Services;

/// <summary>
/// Puts the availability cache behind the "availability-cache" feature flag (UC-93). Flag off: reads and writes skip the cache and every read goes to the database
/// (the behaviour UC-32 already defines without Redis). Invalidation always runs, so turning the flag on again never serves slots from before the pause.
/// The flag lives in App Configuration (refreshed every 5 minutes by default) or, locally, in the "FeatureManagement" section of the configuration; changing it needs no redeploy.
/// Pone la caché de disponibilidad detrás del feature flag "availability-cache" (UC-93). Apagado: lecturas y escrituras saltean la caché y toda lectura va a la base
/// (el comportamiento que UC-32 ya define sin Redis). La invalidación corre siempre, así encender el flag de nuevo nunca sirve franjas anteriores a la pausa.
/// El flag vive en App Configuration (se refresca cada 5 minutos por defecto) o, en local, en la sección "FeatureManagement" de la configuración; cambiarlo no requiere redesplegar.
/// </summary>
internal sealed class FlaggedAvailabilityCache(IAvailabilityCache inner, IFeatureManager features) : IAvailabilityCache
{
    public const string Flag = "availability-cache";

    public async Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct) =>
        await features.IsEnabledAsync(Flag, ct).ConfigureAwait(false)
            ? await inner.GetAsync(tenantId, spaceId, day, durationMinutes, ct).ConfigureAwait(false)
            : null;

    public async Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct)
    {
        if (await features.IsEnabledAsync(Flag, ct).ConfigureAwait(false))
        {
            await inner.SetAsync(tenantId, spaceId, day, durationMinutes, value, ct).ConfigureAwait(false);
        }
    }

    public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct) => inner.InvalidateSpaceAsync(tenantId, spaceId, ct);
}
