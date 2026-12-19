using System.ComponentModel.DataAnnotations;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Rate limit per client (token subject; IP when anonymous), bound from the "RateLimiting" section (options pattern).
/// Límite de pedidos por cliente (sujeto del token; IP si es anónimo), leído de la sección "RateLimiting" (patrón de opciones).
/// </summary>
internal sealed class RateLimitOptions
{
    public const string Section = "RateLimiting";

    [Range(1, 100_000)]
    public int PermitLimit { get; set; } = 100;

    /// <summary>Requests per window for callers with no valid token, counted by IP. / Pedidos por ventana de quienes no tienen token válido, contados por IP.</summary>
    [Range(1, 100_000)]
    public int AnonymousPermitLimit { get; set; } = 20;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}

/// <summary>
/// DEPRECATED(25 → Jobs:SweepCron, ADR-024): only the legacy PendingBookingSweeper reads this. / Solo lo lee el PendingBookingSweeper legado.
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

    /// <summary>Extra synthetic members from Bogus (0 = none, max 500). Needs Enabled. / Miembros sintéticos extra con Bogus (0 = ninguno, máx. 500). Requiere Enabled.</summary>
    public int BulkMembers { get; set; }

    /// <summary>Extra confirmed bookings for those members (max 1000). / Reservas confirmadas extra para esos miembros (máx. 1000).</summary>
    public int BulkBookings { get; set; }
}

/// <summary>
/// Redis for the availability cache (UC-32). Enabled false (the default) means no cache: every read goes to the database.
/// Redis para la caché de disponibilidad (UC-32). Enabled en false (por defecto) significa sin caché: toda lectura va a la base.
/// </summary>
internal sealed class RedisOptions
{
    public const string Section = "Redis";

    public bool Enabled { get; set; }

    public string ConnectionString { get; set; } = "";
}

/// <summary>
/// Database startup behaviour. MigrateOnStartup applies pending EF migrations when the API starts (development and tests);
/// production applies them as a separate deploy step (step 12).
/// Comportamiento de la base al arrancar. MigrateOnStartup aplica las migraciones pendientes al iniciar la API (desarrollo y
/// tests); en producción se aplican como un paso de despliegue aparte (paso 12).
/// </summary>
internal sealed class DatabaseOptions
{
    public const string Section = "Database";

    public bool MigrateOnStartup { get; set; }

    /// <summary>SQL commands slower than this are logged as warnings (UC-223). / Los comandos SQL más lentos que esto se registran como advertencia (UC-223).</summary>
    public int SlowCommandMs { get; set; } = 500;
}

/// <summary>Where the Billing service listens (UC-63). / Dónde escucha el servicio de Facturación (UC-63).</summary>
internal sealed class BillingServiceOptions
{
    public const string Section = "BillingService";

    public string BaseUrl { get; set; } = "http://localhost:5090/";
}
