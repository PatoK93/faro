using System.Diagnostics.Metrics;
using Faro.SharedKernel;

namespace Faro.Ai;

/// <summary>
/// Metrics of the assistant (UC-127), on the shared Faro meter. Tags are bounded: provider and outcome only; no tenant, no question text (NFR-52, NFR-59).
/// Métricas del asistente (UC-127), en el meter compartido de Faro. Etiquetas acotadas: solo proveedor y resultado; sin tenant ni texto de la pregunta.
/// </summary>
public static class AiTelemetry
{
    public static readonly Counter<long> Requests = FaroTelemetry.Meter.CreateCounter<long>("faro.ai.requests", "{request}", "Assistant questions by outcome");

    public static readonly Counter<long> Tokens = FaroTelemetry.Meter.CreateCounter<long>("faro.ai.tokens", "{token}", "Model tokens by direction");

    public static readonly Histogram<double> Duration = FaroTelemetry.Meter.CreateHistogram<double>("faro.ai.duration", "s", "Seconds per assistant question");
}
