namespace Faro.Api.Security;

/// <summary>
/// Hardening headers on every response (API8, security misconfiguration). The API returns JSON only, so the browser is told not to sniff types,
/// never to render it in a frame and not to keep copies of data answers. The documentation UI keeps its own scripts, so only API paths get the strict policy.
/// Cabeceras de endurecimiento en toda respuesta (API8, mala configuración). La API devuelve solo JSON, así que se le dice al navegador que no adivine tipos,
/// que nunca lo muestre en un frame y que no guarde copias de las respuestas con datos. La UI de documentación usa sus propios scripts, por eso solo las rutas de API llevan la política estricta.
/// </summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            // On every path, the public OpenAPI document included (ZAP API scan, step 21). / En toda ruta, también el documento OpenAPI público (escaneo ZAP, paso 21).
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
            {
                headers.CacheControl = "no-store";
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                headers.XFrameOptions = "DENY";
            }

            headers.Remove("Server");
            return Task.CompletedTask;
        });
        return next(context);
    }
}
