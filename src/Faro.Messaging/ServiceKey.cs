using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Faro.Messaging;

/// <summary>
/// Credential between Faro services (UC-76): a shared key sent in a header. Not a user identity; it only says "this caller is another Faro service".
/// The value comes from user-secrets or an environment variable (ServiceAuth:Key); outside Development an empty key stops the service at startup.
/// Credencial entre servicios de Faro (UC-76): una clave compartida en una cabecera. No es una identidad de usuario; solo dice "quien llama es otro servicio de Faro".
/// El valor sale de user-secrets o de una variable de entorno (ServiceAuth:Key); fuera de Development una clave vacía detiene el servicio al arrancar.
/// </summary>
public sealed class ServiceAuthOptions
{
    public const string Section = "ServiceAuth";
    public const string HeaderName = "X-Faro-Service-Key";

    public string Key { get; set; } = string.Empty;
}

public static class ServiceKey
{
    /// <summary>Registers the options and fails at startup (outside Development) if no key is set. / Registra las opciones y falla al arrancar (fuera de Development) si no hay clave.</summary>
    public static IServiceCollection AddServiceKey(this IServiceCollection services, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<ServiceAuthOptions>().BindConfiguration(ServiceAuthOptions.Section)
            .Validate(o => isDevelopment || o.Key.Length >= 16, "Set ServiceAuth:Key (16+ characters) through user-secrets or the environment.")
            .ValidateOnStart();
        return services;
    }

    /// <summary>Requires the service key on the endpoints; a wrong or missing key is a 401. / Exige la clave de servicio en los endpoints; una clave errónea o ausente es 401.</summary>
    public static TBuilder RequireServiceKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Add(b => b.FilterFactories.Add((_, next) => async ctx =>
        {
            var expected = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<ServiceAuthOptions>>().Value.Key;
            var given = ctx.HttpContext.Request.Headers[ServiceAuthOptions.HeaderName].ToString();
            return expected.Length > 0 && Matches(expected, given)
                ? await next(ctx).ConfigureAwait(false)
                : Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized");
        }));
        return builder;
    }

    /// <summary>Adds the key to every outgoing call of an HttpClient. / Agrega la clave a cada llamada saliente de un HttpClient.</summary>
    public static IHttpClientBuilder AddServiceKeyHeader(this IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddTransient<ServiceKeyHandler>();
        return builder.AddHttpMessageHandler<ServiceKeyHandler>();
    }

    // Constant-time comparison over hashes, so neither the content nor the length leaks through timing. / Comparación de tiempo constante sobre hashes: ni el contenido ni el largo se filtran por tiempos.
    private static bool Matches(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)), SHA256.HashData(Encoding.UTF8.GetBytes(given)));

    private sealed class ServiceKeyHandler(IOptions<ServiceAuthOptions> options) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.Remove(ServiceAuthOptions.HeaderName);
            request.Headers.Add(ServiceAuthOptions.HeaderName, options.Value.Key);
            return base.SendAsync(request, cancellationToken);
        }
    }
}
