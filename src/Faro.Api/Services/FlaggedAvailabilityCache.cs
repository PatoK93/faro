using System.Globalization;
using Faro.Bookings.Application;
using Microsoft.FeatureManagement;
using Microsoft.FeatureManagement.FeatureFilters;

namespace Faro.Api.Services;

/// <summary>
/// Puts the availability cache behind the "availability-cache" feature flag (UC-93). Flag off: reads and writes skip the cache and every read goes to the database
/// (the behaviour UC-32 already defines without Redis). Invalidation always runs, so turning the flag on again never serves slots from before the pause.
/// The flag lives in App Configuration (refreshed every 5 minutes by default) or, locally, in the "FeatureManagement" section of the configuration; changing it needs no redeploy.
/// The flag is evaluated per tenant (UC-231): the tenant id is the targeting group, so a "Microsoft.Targeting" filter can turn the cache on for some tenants or a
/// percentage of them (gradual rollout) while a plain true/false keeps working. The context is explicit, not taken from the request, because the jobs read too.
/// Pone la caché de disponibilidad detrás del feature flag "availability-cache" (UC-93). Apagado: lecturas y escrituras saltean la caché y toda lectura va a la base
/// (el comportamiento que UC-32 ya define sin Redis). La invalidación corre siempre, así encender el flag de nuevo nunca sirve franjas anteriores a la pausa.
/// El flag vive en App Configuration (se refresca cada 5 minutos por defecto) o, en local, en la sección "FeatureManagement" de la configuración; cambiarlo no requiere redesplegar.
/// El flag se evalúa por tenant (UC-231): el id del tenant es el grupo de targeting, así un filtro "Microsoft.Targeting" puede prender la caché para algunos tenants
/// o un porcentaje (despliegue gradual) y un true/false simple sigue andando. El contexto es explícito, no sale de la request, porque los jobs también leen.
/// </summary>
internal sealed class FlaggedAvailabilityCache(IAvailabilityCache inner, IFeatureManager features) : IAvailabilityCache
{
    public const string Flag = "availability-cache";

    public async Task<SpaceAvailability?> GetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, CancellationToken ct) =>
        await IsOnAsync(tenantId).ConfigureAwait(false)
            ? await inner.GetAsync(tenantId, spaceId, day, durationMinutes, ct).ConfigureAwait(false)
            : null;

    public async Task SetAsync(Guid tenantId, Guid spaceId, DateOnly day, int durationMinutes, SpaceAvailability value, CancellationToken ct)
    {
        if (await IsOnAsync(tenantId).ConfigureAwait(false))
        {
            await inner.SetAsync(tenantId, spaceId, day, durationMinutes, value, ct).ConfigureAwait(false);
        }
    }

    public Task InvalidateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct) => inner.InvalidateSpaceAsync(tenantId, spaceId, ct);

    // The tenant is both the user and the only group: a percentage spreads tenants, not requests, so one tenant never flips between hits. / El tenant es usuario y único grupo: el porcentaje reparte tenants, no requests.
    private Task<bool> IsOnAsync(Guid tenantId)
    {
        var id = tenantId.ToString("D", CultureInfo.InvariantCulture);
        return features.IsEnabledAsync(Flag, new TargetingContext { UserId = id, Groups = [id] });
    }
}
