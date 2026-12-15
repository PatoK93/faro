"""Metrics and traces over OTLP (UC-127), same names as the .NET assistant had. Tags are bounded: provider and outcome only, never tenant or question text (NFR-52, NFR-59).
Métricas y trazas por OTLP, con los mismos nombres que tenía el asistente en .NET. Etiquetas acotadas: sin tenant ni texto de la pregunta."""

from fastapi import FastAPI
from opentelemetry import metrics, trace
from opentelemetry.exporter.otlp.proto.http.metric_exporter import OTLPMetricExporter
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor
from opentelemetry.sdk.metrics import MeterProvider
from opentelemetry.sdk.metrics.export import PeriodicExportingMetricReader
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor

_meter = metrics.get_meter("faro-ai")
requests = _meter.create_counter("faro.ai.requests", unit="{request}", description="Assistant questions by outcome")
tokens = _meter.create_counter("faro.ai.tokens", unit="{token}", description="Model tokens by direction")
duration = _meter.create_histogram("faro.ai.duration", unit="s", description="Seconds per assistant question")
tracer = trace.get_tracer("faro-ai")


def setup(app: FastAPI, otlp_endpoint: str, version: str) -> None:
    """Without an endpoint the instruments exist but nothing is exported. / Sin endpoint los instrumentos existen pero no se exporta."""
    if not otlp_endpoint:
        return
    resource = Resource.create({"service.name": "faro-ai", "service.version": version})
    metrics.set_meter_provider(
        MeterProvider(resource=resource, metric_readers=[PeriodicExportingMetricReader(OTLPMetricExporter(endpoint=f"{otlp_endpoint}/v1/metrics"))])
    )
    provider = TracerProvider(resource=resource)
    provider.add_span_processor(BatchSpanProcessor(OTLPSpanExporter(endpoint=f"{otlp_endpoint}/v1/traces")))
    trace.set_tracer_provider(provider)
    FastAPIInstrumentor.instrument_app(app, excluded_urls="health/.*")
