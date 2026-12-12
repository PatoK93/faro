using Azure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Faro.Azure;

/// <summary>
/// Optional Azure configuration for any Faro process (UC-91, UC-92). With "KeyVault:Uri" and/or "AppConfig:Endpoint" empty (the default: tests, compose, kind) nothing here
/// runs and the behaviour is the one of v0.11 (NFR-38). With them set, secrets and settings are read with the managed identity: no key, no connection string.
/// Configuración opcional de Azure para cualquier proceso de Faro (UC-91, UC-92). Con "KeyVault:Uri" y "AppConfig:Endpoint" vacíos (por defecto: tests, compose, kind) nada
/// de esto corre y el comportamiento es el de v0.11 (NFR-38). Con valores, los secretos y la configuración se leen con la identidad administrada: sin claves ni connection strings.
/// </summary>
public static class AzureHosting
{
    public const string KeyVaultUriKey = "KeyVault:Uri";
    public const string AppConfigEndpointKey = "AppConfig:Endpoint";

    public const string FlagRefreshSecondsKey = "AppConfig:FlagRefreshSeconds";

    /// <summary>Default time between re-reads of the feature flags (UC-93): 5 minutes keeps each replica under 300 requests a day, inside the App Configuration Free limit. / Tiempo por defecto entre relecturas de los feature flags (UC-93): 5 minutos deja cada réplica en menos de 300 pedidos por día, dentro del límite gratuito de App Configuration.</summary>
    public static readonly TimeSpan DefaultFlagRefresh = TimeSpan.FromMinutes(5);

    /// <summary>Adds Key Vault and App Configuration as configuration sources when their addresses are configured. Call right after creating the builder. / Agrega Key Vault y App Configuration como fuentes de configuración si sus direcciones están configuradas. Llamar justo después de crear el builder.</summary>
    public static WebApplicationBuilder AddFaroAzure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var vault = builder.Configuration[KeyVaultUriKey];
        var appConfig = builder.Configuration[AppConfigEndpointKey];
        if (string.IsNullOrWhiteSpace(vault) && string.IsNullOrWhiteSpace(appConfig))
        {
            return builder;
        }

        // DefaultAzureCredential: the managed identity in Azure (AZURE_CLIENT_ID picks the user-assigned one), the developer's `az login` locally.
        // DefaultAzureCredential: la identidad administrada en Azure (AZURE_CLIENT_ID elige la asignada por usuario), el `az login` del desarrollador en local.
        var credential = new DefaultAzureCredential();
        if (!string.IsNullOrWhiteSpace(vault))
        {
            builder.Configuration.AddAzureKeyVault(new Uri(vault), credential);
        }

        if (!string.IsNullOrWhiteSpace(appConfig))
        {
            builder.Configuration.AddAzureAppConfiguration(o => o
                .Connect(new Uri(appConfig), credential)
                .UseFeatureFlags(f => f.SetRefreshInterval(TimeSpan.FromSeconds(builder.Configuration.GetValue<int?>(FlagRefreshSecondsKey) ?? (int)DefaultFlagRefresh.TotalSeconds))));
            builder.Services.AddAzureAppConfiguration();
        }

        return builder;
    }

    /// <summary>Turns on the refresh of App Configuration per request (feature flags, UC-93). No-op when App Configuration is not configured. / Activa el refresco de App Configuration por request (feature flags, UC-93). No hace nada sin App Configuration.</summary>
    public static IApplicationBuilder UseFaroAzure(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return string.IsNullOrWhiteSpace(app.Configuration[AppConfigEndpointKey]) ? app : app.UseAzureAppConfiguration();
    }
}
