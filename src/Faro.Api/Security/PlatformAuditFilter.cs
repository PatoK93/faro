namespace Faro.Api.Security;

/// <summary>
/// Leaves one log line per platform-operator call (who, which route): the operator crosses tenants, so every use is traceable (BR-63, UC-228).
/// It logs the token's "sub" (a pseudonymous id), never the token or the body.
/// Deja una línea de log por cada llamada del operador de plataforma (quién, qué ruta): el operador cruza tenants, así que cada uso es rastreable (BR-63, UC-228).
/// Registra el "sub" del token (un id seudónimo), nunca el token ni el cuerpo.
/// </summary>
internal sealed class PlatformAuditFilter(ILogger<PlatformAuditFilter> logger) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        var subject = http.User.FindFirst("sub")?.Value ?? "unknown";
        AuthLog.PlatformAccess(logger, http.Request.Method, http.Request.Path.Value ?? string.Empty, subject);
        return next(context);
    }
}
