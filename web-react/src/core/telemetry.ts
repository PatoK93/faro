import { SpanStatusCode, trace } from '@opentelemetry/api';
import { OTLPTraceExporter } from '@opentelemetry/exporter-trace-otlp-http';
import { DocumentLoadInstrumentation } from '@opentelemetry/instrumentation-document-load';
import { FetchInstrumentation } from '@opentelemetry/instrumentation-fetch';
import { XMLHttpRequestInstrumentation } from '@opentelemetry/instrumentation-xml-http-request';
import { registerInstrumentations } from '@opentelemetry/instrumentation';
import { resourceFromAttributes } from '@opentelemetry/resources';
import { BatchSpanProcessor, type SpanProcessor, WebTracerProvider } from '@opentelemetry/sdk-trace-web';
import { ATTR_SERVICE_NAME, ATTR_SERVICE_VERSION } from '@opentelemetry/semantic-conventions';

export interface TelemetryConfig {
  /** OTLP/HTTP traces URL base of the collector, e.g. http://localhost:4318. / URL base OTLP/HTTP del collector. */
  otlpEndpoint: string;
  apiBaseUrl: string;
  version: string;
}

const escape = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/**
 * Matches exactly the API origin, so `traceparent` is sent only there (FE-21, NFR-55), like the token (FE-12): "http://localhost:5080.evil.test" must not match.
 * Coincide exactamente con el origen de la API, así `traceparent` se envía solo ahí (FE-21, NFR-55), igual que el token (FE-12).
 */
export const apiUrlPattern = (apiBaseUrl: string): RegExp => new RegExp(`^${escape(apiBaseUrl)}(/|\\?|$)`);

/** The OTLP endpoint is never traced itself, or every export would create a span that exports another. / El endpoint OTLP no se traza, o cada export crearía un span que exporta otro. */
export const otlpUrlPattern = (otlpEndpoint: string): RegExp => new RegExp(`^${escape(otlpEndpoint)}`);

const MAX_MESSAGE = 200;

/**
 * Records an unhandled error as a span with an exception event (FE-22). Only the error name and a truncated message: no stack with file paths, no request bodies,
 * nothing from the user's session (NFR-52, NFR-55).
 * Registra un error no controlado como un span con un evento de excepción (FE-22). Solo el nombre del error y un mensaje truncado: sin stack, sin cuerpos de request.
 */
export function recordError(error: unknown, source: string): void {
  const name = error instanceof Error ? error.name : 'Error';
  const message = (error instanceof Error ? error.message : String(error)).slice(0, MAX_MESSAGE);
  const span = trace.getTracer('faro-web-react').startSpan('frontend.error', { attributes: { 'faro.error.source': source } });
  span.addEvent('exception', { 'exception.type': name, 'exception.message': message });
  span.setStatus({ code: SpanStatusCode.ERROR, message });
  span.end();
}

/**
 * Starts browser tracing: page load, fetch and XHR spans, `traceparent` toward the API only, and unhandled errors, exported by OTLP/HTTP (FE-21, FE-22).
 * Returns a function that stops it. A failing collector never affects the app: exports are batched and errors are swallowed by the SDK.
 * Arranca la traza del navegador: carga de página, fetch y XHR, `traceparent` solo hacia la API y errores no controlados, exportados por OTLP/HTTP (FE-21, FE-22).
 */
export function startTelemetry(cfg: TelemetryConfig, processors?: SpanProcessor[], target: Window = window): () => void {
  const provider = new WebTracerProvider({
    resource: resourceFromAttributes({ [ATTR_SERVICE_NAME]: 'faro-web-react', [ATTR_SERVICE_VERSION]: cfg.version }),
    spanProcessors: processors ?? [new BatchSpanProcessor(new OTLPTraceExporter({ url: `${cfg.otlpEndpoint.replace(/\/$/, '')}/v1/traces` }))],
  });
  provider.register();

  const propagate = [apiUrlPattern(cfg.apiBaseUrl)];
  const ignore = [otlpUrlPattern(cfg.otlpEndpoint)];
  const unregister = registerInstrumentations({
    instrumentations: [
      new DocumentLoadInstrumentation(),
      new FetchInstrumentation({ propagateTraceHeaderCorsUrls: propagate, ignoreUrls: ignore }),
      new XMLHttpRequestInstrumentation({ propagateTraceHeaderCorsUrls: propagate, ignoreUrls: ignore }),
    ],
  });

  const onError = (e: ErrorEvent) => recordError(e.error ?? e.message, 'window.error');
  const onRejection = (e: PromiseRejectionEvent) => recordError(e.reason, 'unhandledrejection');
  target.addEventListener('error', onError);
  target.addEventListener('unhandledrejection', onRejection);

  return () => {
    target.removeEventListener('error', onError);
    target.removeEventListener('unhandledrejection', onRejection);
    unregister();
    void provider.shutdown();
  };
}
