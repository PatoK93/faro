# ADR-015: OpenTelemetry with a local Grafana stack, SLOs as code / OpenTelemetry con stack local de Grafana, SLOs como código

Status: current

Date / Fecha: 2026-12-14. Step / Paso: 14 (v0.14). Spec: UC-110 to UC-117, NFR-51 to NFR-56, FE-21, FE-22. How to use it: `docs/observability.md`.

## Context / Contexto

**EN:** Roadmap step 14 teaches logs, metrics and traces, correlation, SLOs, percentiles and alerts, with OpenTelemetry as the neutral standard and Application Insights as the Azure option. Azure is off the table (premise 17).
**ES:** El paso 14 enseña logs, métricas y trazas, correlación, SLOs, percentiles y alertas, con OpenTelemetry como estándar y Application Insights como opción de Azure. Azure no se usa (premisa 17).

## Decisions / Decisiones

1. **EN:** OpenTelemetry SDK for .NET (no vendor agent), exported by OTLP. One package, `Faro.Observability`, wires both services; `FaroTelemetry` (`ActivitySource` + `Meter`) lives in the shared kernel so modules can emit without depending on exporters. Domain code stays free of telemetry.
2. **EN:** Backend: `grafana/otel-lgtm` in Compose only (free, one container, pinned tag). Helm gets just the OTLP endpoint value (decision of 2026-12-14). Not for production: no persistence, no authentication.
3. **EN:** Context crosses the transactional outbox with a nullable `TraceParent` column (migration `OutboxTraceParent` in both databases; expand-only, so an app rollback is safe, NFR-46) and a `TraceParent` field on the envelope (optional, old messages still read). Spans: `outbox publish <queue>` (producer) and `process <Type>` (consumer).
4. **EN:** The correlation id defaults to the trace id; `X-Correlation-Id` inbound still wins. Problem Details `traceId` is the W3C trace id.
5. **EN:** SLOs: availability 99.5% and p95 < 300 ms on the bookings API, alerts on burn rate over two windows, all as generated provisioning files (`deploy/observability/gen-*.js`). Alerts only in Grafana's UI.
6. **EN:** Azure Monitor exporter included but off unless a connection string is set (decision of 2026-12-14); no resource is created.
7. **EN:** Browser: OpenTelemetry web SDK loaded lazily only when `/config.json` sets `telemetry.otlpEndpoint`; `traceparent` goes only to the API origin; unhandled errors become spans with name and truncated message.
8. **EN:** Metrics never carry tenant, member or booking ids (cardinality, NFR-52).

## Not applied or not verified / No aplicado o no verificado

- **EN:** Tail sampling, exemplars (metric to trace links), the Application Insights dashboard and KQL against a real workspace: not done (single local collector, premise 17).
- **EN:** The collector has no authentication and the browser exports to it directly: acceptable locally only. In production the browser would go through the API's origin or an authenticated gateway.
- **EN:** `BookingsCreated` counts when the booking is added, before the commit; a rolled-back transaction (deadlock retry, conflict) can count twice or once for nothing. Good enough for a rate, not for accounting.
- **EN:** The p95 is interpolated from default histogram buckets (no 300 ms bucket).
- **EN:** Web SDK packages need an npm `overrides` for `@opentelemetry/api` 1.10 (ecosystem versions are out of sync); see `docs/observability.md`.
- **ES:** No hecho: muestreo por cola, exemplars, tablero y KQL de Application Insights reales. El collector local no tiene autenticación. El contador de reservas cuenta antes del commit. El p95 es interpolado. El SDK web necesita un `override` de npm.
