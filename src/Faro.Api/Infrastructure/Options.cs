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

/// <summary>
/// Browser origins allowed to call the API (CORS), from the "Cors" section. The front is a different origin
/// (e.g. http://localhost:4200), and the browser, not the server, enforces this check.
/// Orígenes de navegador autorizados a llamar a la API (CORS), de la sección "Cors". El front es otro origen
/// (p. ej. http://localhost:4200) y el chequeo lo hace el navegador, no el servidor.
/// </summary>
internal sealed class CorsOptions
{
    public const string Section = "Cors";

    public string[] AllowedOrigins { get; set; } = [];
}

/// <summary>
/// Synthetic demo data loaded at startup when enabled (spec section 10). Never enabled by default.
/// Datos sintéticos de demo cargados al arrancar si está activo (sección 10 de la spec). Nunca activo por defecto.
/// </summary>
internal sealed class SeedOptions
{
    public const string Section = "Seed";

    public bool Enabled { get; set; }
}
