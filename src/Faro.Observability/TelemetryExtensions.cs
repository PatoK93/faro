using Azure.Monitor.OpenTelemetry.Exporter;
using Faro.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Faro.Observability;

/// <summary>Telemetry settings (section "Telemetry"). / Ajustes de telemetría (sección "Telemetry").</summary>
public sealed class TelemetryOptions
{
    public const string Section = "Telemetry";

    /// <summary>Master switch. Off: nothing is created or exported. / Interruptor general. Apagado: no se crea ni exporta nada.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Fraction of root traces kept, 0 to 1 (UC-117). Children follow their parent's decision. / Fracción de trazas raíz que se guardan, de 0 a 1 (UC-117). Los hijos siguen la decisión del padre.</summary>
    public double SamplingRatio { get; set; } = 1.0;

    /// <summary>OTLP endpoint (e.g. http://localhost:4317). Empty: OTEL_EXPORTER_OTLP_ENDPOINT decides; none set, nothing is exported. / Endpoint OTLP. Vacío: decide OTEL_EXPORTER_OTLP_ENDPOINT; sin ninguno, no se exporta.</summary>
    public string? OtlpEndpoint { get; set; }

    /// <summary>Azure Monitor / Application Insights connection string. Empty (the default, premise 17): that exporter is not added. / Cadena de conexión de Azure Monitor. Vacía (por defecto, premisa 17): ese exportador no se agrega.</summary>
    public string? AzureMonitorConnectionString { get; set; }

}

public static class TelemetryExtensions
{
    /// <summary>
    /// Adds OpenTelemetry logs, metrics and traces for one Faro service (UC-110 to UC-112). The exporters never block or break the app: if the collector is
    /// down, data is dropped (NFR-53).
    /// Agrega logs, métricas y trazas de OpenTelemetry para un servicio de Faro (UC-110 a UC-112). Los exportadores nunca bloquean ni rompen la app: si el
    /// collector cae, se descartan datos (NFR-53).
    /// </summary>
    public static WebApplicationBuilder AddFaroTelemetry(this WebApplicationBuilder builder, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = builder.Configuration.GetSection(TelemetryOptions.Section).Get<TelemetryOptions>() ?? new TelemetryOptions();
        if (!options.Enabled)
        {
            return builder;
        }

        var otlp = !string.IsNullOrWhiteSpace(options.OtlpEndpoint) || !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);
        var azure = !string.IsNullOrWhiteSpace(options.AzureMonitorConnectionString);
        var version = typeof(TelemetryExtensions).Assembly.GetName().Version?.ToString() ?? "0";

        builder.Logging.AddOpenTelemetry(o =>
        {
            o.IncludeScopes = true;
            o.IncludeFormattedMessage = true;
            if (otlp)
            {
                o.AddOtlpExporter(e => Configure(e, options));
            }
        });

        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName, serviceVersion: version))
            .WithMetrics(m =>
            {
                m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation().AddMeter(FaroTelemetry.SourceName);
                // Exemplars (gaps step 14, UC-233): a measurement taken inside a sampled span keeps its trace id, so a latency spike in Grafana links to the trace in Tempo.
                // Exemplars (gaps paso 14, UC-233): una medición tomada dentro de un span muestreado guarda su trace id; un pico de latencia en Grafana lleva a la traza en Tempo.
                m.SetExemplarFilter(ExemplarFilterType.TraceBased);
                if (otlp)
                {
                    m.AddOtlpExporter(e => Configure(e, options));
                }
            })
            .WithTracing(t =>
            {
                t.SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(Math.Clamp(options.SamplingRatio, 0, 1))))
                    .AddAspNetCoreInstrumentation(a => a.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal))
                    .AddHttpClientInstrumentation()
                    // SQL text (db.query.text) is parameterized by EF Core, so values never reach the span. / El texto SQL lo parametriza EF Core: los valores no llegan al span.
                    .AddSqlClientInstrumentation()
                    .AddSource(FaroTelemetry.SourceName)
                    .AddSource("Azure.*");
                if (otlp)
                {
                    t.AddOtlpExporter(e => Configure(e, options));
                }
            });

        if (azure)
        {
            // Off unless a connection string is configured; no Azure resource is created by Faro (premise 17). / Apagado salvo que haya cadena de conexión; Faro no crea recursos de Azure (premisa 17).
            otel.UseAzureMonitorExporter(a => a.ConnectionString = options.AzureMonitorConnectionString);
        }

        return builder;
    }

    private static void Configure(OpenTelemetry.Exporter.OtlpExporterOptions e, TelemetryOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.OtlpEndpoint))
        {
            e.Endpoint = new Uri(options.OtlpEndpoint);
        }
    }
}
