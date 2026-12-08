using System.ComponentModel.DataAnnotations;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Rate limit per client IP, bound from the "RateLimiting" section (options pattern).
/// Límite de pedidos por IP de cliente, leído de la sección "RateLimiting" (patrón de opciones).
/// </summary>
internal sealed class RateLimitOptions
{
    public const string Section = "RateLimiting";

    [Range(1, 100_000)]
    public int PermitLimit { get; set; } = 100;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}

/// <summary>
/// How often the sweeper looks for pending bookings past their expiry (BR-09).
/// Cada cuánto el barredor busca reservas pendientes vencidas (BR-09).
/// </summary>
internal sealed class ExpirationOptions
{
    public const string Section = "Expiration";

    [Range(1, 3600)]
    public int SweepSeconds { get; set; } = 30;
}
