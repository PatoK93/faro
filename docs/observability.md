# Observability / Observabilidad (step 14, v0.14)

Status: current

**EN:** Logs, metrics and traces for the API and Billing, a local backend (Grafana, Tempo, Loki, Prometheus in one container), two SLOs with burn-rate alerts, load tests with k6, and a postmortem. Spec: UC-110 to UC-117, NFR-51 to NFR-56, FE-21, FE-22. Decisions: [ADR-015](adr/ADR-015-observability.md). Postmortem: [2026-12-14 missing member index](postmortems/2026-12-14-missing-member-index.md).
**ES:** Logs, métricas y trazas de la API y de Facturación, un backend local (Grafana, Tempo, Loki y Prometheus en un contenedor), dos SLOs con alertas por burn-rate, pruebas de carga con k6 y un postmortem.

## Run it / Correrlo

```
cd deploy/compose; docker compose up -d --build      # includes "otel" (grafana/otel-lgtm) and "collector" (tail sampling, gaps step 14)
node deploy/observability/check-sampling.js -exemplars   # proves tail sampling and exemplars (ADR-040) / prueba muestreo por cola y exemplars
# Grafana http://localhost:3000 (admin / admin), dashboard "Faro · overview and SLOs", folder Faro for the alerts
docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=10 -e DURATION=60s grafana/k6 run - < perf/booking.js
```

**EN:** Needs about 2 to 3 GB of free memory for the `otel` container on top of the rest of the stack. Without `Telemetry:OtlpEndpoint` (or `OTEL_EXPORTER_OTLP_ENDPOINT`) the services create telemetry but export nothing; `Telemetry:Enabled=false` turns it all off.
**ES:** El contenedor `otel` necesita unos 2 a 3 GB libres de memoria además del resto. Sin `Telemetry:OtlpEndpoint` no se exporta nada; `Telemetry:Enabled=false` lo apaga todo.

## The three signals / Las tres señales

| Signal / Señal | Where it comes from / De dónde sale | Look at it in / Dónde verla |
|---|---|---|
| Logs | JSON on the console (as before) and OTLP; each line has `trace_id`, `span_id`, `CorrelationId`, `TenantId` | Grafana → Explore → Loki: `{service_name="faro-api"} \| trace_id="<id>"` |
| Metrics / Métricas | ASP.NET Core (`http.server.request.duration`), runtime, and the `Faro` meter (`faro.bookings.created`, `faro.payments.results`, `faro.messages.sent`, `faro.messages.processed`, `faro.messages.dead_lettered`, `faro.outbox.latency`) | Dashboard, or Explore → Prometheus |
| Traces / Trazas | ASP.NET Core, HttpClient, SqlClient (SQL spans), the `Faro` source (outbox publish, message process), the browser | Explore → Tempo; a booking confirm is one trace: API → outbox → Service Bus → Billing → SQL → reply → API |

**EN:** The correlation id of a request without an inbound `X-Correlation-Id` **is** its trace id, and the `traceId` of every Problem Details is the W3C trace id: paste it in Tempo. The trace crosses the outbox because `OutboxMessage.TraceParent` stores the `traceparent` and the envelope carries it to the consumer.
**ES:** El id de correlación de una request sin `X-Correlation-Id` entrante **es** su trace id, y el `traceId` de cada Problem Details es el trace id W3C: pegarlo en Tempo. La traza cruza el outbox porque `OutboxMessage.TraceParent` guarda el `traceparent` y el sobre lo lleva al consumidor.

## Cardinality and cost / Cardinalidad y costo

- **EN:** Metric tags are bounded: route template, method, status code, queue, consumer, outcome, payment result. **Never** tenant, member or booking id as a tag (one series per value would explode Prometheus and a SaaS bill); those go in trace attributes (`faro.tenant_id`) and logs.
- **EN:** Sampling (ADR-040, UC-233): the apps keep `Telemetry:SamplingRatio` at 1 (a parent-based ratio sampler, still configurable) and send everything to the `collector`, which decides when the trace is complete: every error, every trace over 500 ms and 10% of the rest. Head sampling cannot do this: it decides at the first span. Metrics are never sampled, so SLOs and alerts do not move. **Exemplars:** histogram points carry the trace id (`ExemplarFilterType.TraceBased`); the p50/p95/p99 panel shows them and each opens its trace in Tempo.
- **EN:** SQL text (`db.query.text`) is in spans; EF Core parameterizes it, so values do not appear. Health endpoints are excluded from traces.
- **ES:** Etiquetas de métricas acotadas; nunca tenant, socio o reserva. Muestreo por cola en el `collector` (ADR-040): toda traza con error, toda de más de 500 ms y el 10% del resto; las apps siguen al 100%. Las métricas no se muestrean. Exemplars: los puntos del histograma llevan el trace id y abren la traza en Tempo. El texto SQL va parametrizado. Los health checks no generan trazas.

## SLOs and alerts / SLOs y alertas

| SLO | Objective / Objetivo | SLI (PromQL on the bookings routes of `faro-api`) | Alerts |
|---|---|---|---|
| SLO-1 availability | 99.5% of requests without 5xx (error budget 0.5%) | `1 - 5xx rate / total rate` | fast burn: 5m **and** 1h above 14.4x (page); slow burn: 30m **and** 6h above 6x (ticket) |
| Symptom (step 22) | no SLO: over 50% of non-429 booking requests answer 5xx | `5xx / requests not 429` | 2m **and** 5m (page); not diluted by 429 floods |
| SLO-2 latency | p95 of `POST .../bookings` below 300 ms | `histogram_quantile(0.95, ...)` | 5m **and** 1h above 300 ms (page) |

**EN:** Burn rate = error ratio / budget (0.005). 14.4x for 1 hour spends 2% of a 30-day budget. Two windows avoid paging for a blip and keep paging while it still hurts. The histogram has no 300 ms bucket (default boundaries 250 and 500 ms), so p95 is interpolated: good enough for the alert, say so when reading it. Rules are code: `deploy/observability/gen-alerts.js` writes `grafana/faro-alerting.yaml`; the dashboard comes from `gen-dashboard.js`. Alerts stay in Grafana's UI (no email or Slack: decision of 2026-12-14).
**ES:** Burn rate = proporción de error / presupuesto (0,005). 14,4x durante 1 hora gasta el 2% del presupuesto de 30 días. Dos ventanas: no avisa un pico, y sigue avisando mientras duele. El histograma no tiene bucket de 300 ms, así que el p95 es interpolado. Las reglas son código: se regeneran con los scripts `gen-*.js`.

## Alerts and the postmortem flow / Alertas y flujo de postmortem

**EN (step 22):** one runbook per alert, budget policy, on-call and a game-day post-mortem are in [docs/ops](ops/README.md); the dashboard has an "Error budget" row. **ES:** runbooks, política y guardia en `docs/ops`.

1. **Alert fires** (Grafana → Alerting) → open the dashboard: which SLO, which route, since when.
2. **Slowest traces** panel (TraceQL `{ resource.service.name = "faro-api" && duration > 300ms }`) → open one.
3. **Find the span** that takes the time: in the postmortem it was a `SELECT [bookings].[Bookings]` SQL span; its `db.query.text` is the query.
4. **Hypothesis → measurement**: reproduce in SQL (`SET STATISTICS IO ON`, execution plan), check the index. Confirm before fixing.
5. **Fix, re-measure** with the same k6 run, write the postmortem without blame (`docs/postmortems/`).

## Azure Monitor / Application Insights (not deployed) / (sin desplegar)

**EN:** Premise 17: no Azure. `Faro.Observability` adds the Azure Monitor exporter **only if** `Telemetry:AzureMonitorConnectionString` is set; nothing creates an Application Insights resource. Equivalent KQL for the Grafana panels, to use if it is ever turned on (Application Insights `requests` and `dependencies` tables; unverified against a real workspace):

```kusto
// SLO-1: availability of the bookings API, 5 minute bins
requests | where name has "bookings" | summarize total = count(), failed = countif(toint(resultCode) >= 500) by bin(timestamp, 5m)
| extend availability = 1.0 - todouble(failed) / total
// SLO-2: p95 of create booking
requests | where name startswith "POST" and name has "bookings" | summarize p95 = percentile(duration, 95) by bin(timestamp, 5m)
// slowest SQL dependencies of a request / dependencias SQL más lentas
dependencies | where type == "SQL" | top 10 by duration desc | project timestamp, operation_Id, name, duration
```

**ES:** Premisa 17: sin Azure. El exportador de Azure Monitor se agrega solo si hay cadena de conexión; ningún recurso se crea. KQL equivalente arriba, sin verificar contra un workspace real.

## Roadmap content not applied / Contenido del roadmap no aplicado

- **EN:** "Application Insights dashboard" is not built or run (premise 17); only the exporter and the KQL above. "Diagnóstico en vivo": `dotnet-counters` and dumps are practiced in `dotnet-labs/step-4-memory-leak`, and since gaps step 14 (2026-12-20) `dotnet-trace` too (a CPU sampling trace of the leaking app, read as top frames); here the traces and runtime metrics cover the rest.
- **EN:** The OpenTelemetry web packages are mixed versions on purpose: the stable SDK (2.12) declares `@opentelemetry/api` below 1.10 while the instrumentations (0.302) need 1.10; `package.json` pins `api` 1.10 with an override. Revisit when the SDK 3.0 is stable.
- **ES:** El tablero de Application Insights no se arma (premisa 17), solo el exportador y la KQL. Diagnóstico en vivo: `dotnet-counters` y dumps en `dotnet-labs/step-4-memory-leak`, y desde el paso 14 de gaps también `dotnet-trace`. Los paquetes web de OpenTelemetry van en versiones mezcladas a propósito (override de `@opentelemetry/api` 1.10) hasta que el SDK 3.0 sea estable.
