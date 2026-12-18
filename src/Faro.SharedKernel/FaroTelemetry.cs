using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Faro.SharedKernel;

/// <summary>
/// The one ActivitySource and Meter of Faro (step 14). They live here because every module may depend on the shared kernel; only Faro.Observability wires
/// the exporters. Metric tags are bounded on purpose: no tenant, member or booking id (cardinality, NFR-52); those go in traces and logs.
/// El único ActivitySource y Meter de Faro (paso 14). Viven aquí porque todo módulo puede depender del núcleo compartido; solo Faro.Observability conecta los
/// exportadores. Las etiquetas de métricas son acotadas a propósito: sin id de tenant, socio ni reserva (cardinalidad, NFR-52); eso va en trazas y logs.
/// </summary>
public static class FaroTelemetry
{
    public const string SourceName = "Faro";

    public static readonly ActivitySource Source = new(SourceName);

    public static readonly Meter Meter = new(SourceName);

    /// <summary>Bookings created (UC-112). / Reservas creadas.</summary>
    public static readonly Counter<long> BookingsCreated = Meter.CreateCounter<long>("faro.bookings.created", "{booking}", "Bookings created");

    /// <summary>Payment outcomes by result: approved, rejected, timed_out. / Resultados de pago.</summary>
    public static readonly Counter<long> PaymentResults = Meter.CreateCounter<long>("faro.payments.results", "{payment}", "Payment outcomes by result");

    /// <summary>Messages sent by the outbox publisher, by queue. / Mensajes enviados por el publicador del outbox.</summary>
    public static readonly Counter<long> MessagesSent = Meter.CreateCounter<long>("faro.messages.sent", "{message}", "Messages sent by queue");

    /// <summary>Messages handled by a consumer, by consumer and outcome (ok, duplicate, failed). / Mensajes manejados.</summary>
    public static readonly Counter<long> MessagesProcessed = Meter.CreateCounter<long>("faro.messages.processed", "{message}", "Messages handled by consumer and outcome");

    /// <summary>Messages parked in a dead-letter queue by the consumer, by consumer. / Mensajes enviados a dead-letter.</summary>
    public static readonly Counter<long> DeadLettered = Meter.CreateCounter<long>("faro.messages.dead_lettered", "{message}", "Messages dead-lettered");

    /// <summary>Background jobs that failed after their last retry, by job type (TD-68). / Trabajos en segundo plano que fallaron tras el último reintento, por tipo.</summary>
    public static readonly Counter<long> JobsFailed = Meter.CreateCounter<long>("faro.jobs.failed", "{job}", "Background jobs failed for good");

    /// <summary>Time a message waited in the outbox before being sent. / Tiempo que un mensaje esperó en el outbox.</summary>
    public static readonly Histogram<double> OutboxLatency = Meter.CreateHistogram<double>("faro.outbox.latency", "s", "Seconds between enqueue and send");
}
