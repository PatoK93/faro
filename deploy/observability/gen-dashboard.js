// Generates the Faro dashboard as code (UC-113). Run from deploy/observability: node gen-dashboard.js. / Genera el tablero de Faro como código. Correr desde deploy/observability.
const fs = require('fs');
const P = { type: 'prometheus', uid: 'prometheus' };
const BK = 'service_name="faro-api",http_route=~".*/bookings/?"';
const BKPOST = BK + ',http_request_method="POST"';
const ERR = (w) => `(sum(rate(http_server_request_duration_seconds_count{${BK},http_response_status_code=~"5.."}[${w}])) or vector(0)) / sum(rate(http_server_request_duration_seconds_count{${BK}}[${w}]))`;
const AV = (w) => `1 - ${ERR(w)}`;
const P95 = (w) => `histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{${BKPOST}}[${w}])))`;
let id = 1;
const panel = (type, title, x, y, w, h, targets, extra = {}) => ({ id: id++, type, title, datasource: P, gridPos: { x, y, w, h }, targets: targets.map((t, i) => ({ refId: String.fromCharCode(65 + i), datasource: P, ...t })), ...extra });
const q = (expr, legendFormat) => ({ expr, legendFormat: legendFormat || '__auto' });
// Exemplars on (gaps step 14, UC-233): the dots on the latency series carry a trace id; clicking one opens the trace in Tempo. / Exemplars: los puntos llevan trace id y abren la traza en Tempo.
const qx = (expr, legendFormat) => ({ ...q(expr, legendFormat), exemplar: true });
const row = (title, y) => ({ id: id++, type: 'row', title, gridPos: { x: 0, y, w: 24, h: 1 }, collapsed: false, panels: [] });
const panels = [
  panel('timeseries', 'Requests refused by the rate limiter (429) per second', 0, 57, 12, 6, [q('sum by (http_route) (rate(http_server_request_duration_seconds_count{service_name="faro-api",http_response_status_code="429"}[1m]))', '{{http_route}}')], { fieldConfig: { defaults: { unit: 'reqps' }, overrides: [] } }), // TD-50

  row('SLOs', 0),
  panel('stat', 'SLO-1 availability (30m) · target 99.5%', 0, 1, 6, 5, [q(AV('30m'))], { fieldConfig: { defaults: { unit: 'percentunit', decimals: 3, thresholds: { mode: 'absolute', steps: [{ color: 'red', value: null }, { color: 'green', value: 0.995 }] } }, overrides: [] } }),
  panel('stat', 'SLO-2 p95 create booking (5m) · target < 300 ms', 6, 1, 6, 5, [q(P95('5m'))], { fieldConfig: { defaults: { unit: 's', decimals: 3, thresholds: { mode: 'absolute', steps: [{ color: 'green', value: null }, { color: 'red', value: 0.3 }] } }, overrides: [] } }),
  panel('timeseries', 'Error budget burn rate (1 = spending exactly the budget)', 12, 1, 12, 5, [q(`${ERR('5m')} / 0.005`, 'burn 5m'), q(`${ERR('1h')} / 0.005`, 'burn 1h')]),
  row('RED · faro-api', 6),
  panel('timeseries', 'Requests per second by route', 0, 7, 8, 8, [q('sum by (http_route) (rate(http_server_request_duration_seconds_count{service_name="faro-api",http_route!~"/health.*"}[1m]))', '{{http_route}}')], { fieldConfig: { defaults: { unit: 'reqps' }, overrides: [] } }),
  panel('timeseries', 'Errors (5xx) per second', 8, 7, 8, 8, [q('sum by (http_route) (rate(http_server_request_duration_seconds_count{service_name="faro-api",http_response_status_code=~"5.."}[1m]))', '{{http_route}}')], { fieldConfig: { defaults: { unit: 'reqps' }, overrides: [] } }),
  panel('timeseries', 'Duration p50 / p95 / p99', 16, 7, 8, 8, ['0.5', '0.95', '0.99'].map((p) => qx(`histogram_quantile(${p}, sum by (le) (rate(http_server_request_duration_seconds_bucket{service_name="faro-api",http_route!~"/health.*"}[1m])))`, 'p' + Number(p) * 100)), { fieldConfig: { defaults: { unit: 's' }, overrides: [] } }),
  row('Saga · bookings, payments, messages', 15),
  panel('timeseries', 'Bookings created / min', 0, 16, 6, 7, [q('sum(rate(faro_bookings_created_total[1m])) * 60')]),
  panel('timeseries', 'Payment results / min', 6, 16, 6, 7, [q('sum by (result) (rate(faro_payments_results_total[1m])) * 60', '{{result}}')]),
  panel('timeseries', 'Messages processed / min by consumer and outcome', 12, 16, 6, 7, [q('sum by (consumer, outcome) (rate(faro_messages_processed_total[1m])) * 60', '{{consumer}} {{outcome}}')]),
  panel('timeseries', 'Dead-lettered / min · outbox latency p95 (s)', 18, 16, 6, 7, [q('sum by (queue) (rate(faro_messages_dead_lettered_total[5m])) * 60', 'dead-letter {{queue}}'), q('histogram_quantile(0.95, sum by (le) (rate(faro_outbox_latency_seconds_bucket[5m])))', 'outbox p95')]),
  row('Runtime', 23),
  panel('timeseries', 'Working set', 0, 24, 6, 6, [q('dotnet_process_memory_working_set_bytes{service_name=~"faro-.*"}', '{{service_name}}')], { fieldConfig: { defaults: { unit: 'bytes' }, overrides: [] } }),
  panel('timeseries', 'Thread pool queue length', 6, 24, 6, 6, [q('dotnet_thread_pool_queue_length{service_name=~"faro-.*"}', '{{service_name}}')]),
  panel('timeseries', 'GC pause (s/s)', 12, 24, 6, 6, [q('rate(dotnet_gc_pause_time_seconds_total{service_name=~"faro-.*"}[1m])', '{{service_name}}')]),
  panel('timeseries', 'Background jobs failed for good (15m) by job', 18, 24, 6, 6, [q('sum by (job) (increase(faro_jobs_failed_total[15m]))', '{{job}}')]),
  row('Traces and logs (click a trace_id to jump)', 30),
  { id: id++, type: 'table', title: 'Slowest traces of faro-api (> 300 ms)', datasource: { type: 'tempo', uid: 'tempo' }, gridPos: { x: 0, y: 31, w: 12, h: 10 }, targets: [{ refId: 'A', datasource: { type: 'tempo', uid: 'tempo' }, queryType: 'traceql', query: '{ resource.service.name = "faro-api" && duration > 300ms }', limit: 20, tableType: 'traces' }] },
  { id: id++, type: 'logs', title: 'Warnings and errors', datasource: { type: 'loki', uid: 'loki' }, gridPos: { x: 12, y: 31, w: 12, h: 10 }, options: { enableLogDetails: true, wrapLogMessage: true, sortOrder: 'Descending' }, targets: [{ refId: 'A', datasource: { type: 'loki', uid: 'loki' }, expr: '{service_name=~"faro-.*"} | severity_text =~ "Warning|Error|Critical"' }] },
  // AI (step 15C, UC-140): faro-ai exports these by OTLP; no tenant, user or text is ever a label. / IA (paso 15C): faro-ai los exporta por OTLP; ningún tenant, usuario ni texto es etiqueta.
  row('AI · assistant and booking agent (faro-ai)', 41),
  panel('timeseries', 'Agent runs / min by outcome', 0, 42, 6, 7, [q('sum by (outcome) (rate(faro_ai_agent_runs_total[5m])) * 60', '{{outcome}}')]),
  panel('timeseries', 'Model tokens / min by direction', 6, 42, 6, 7, [q('sum by (direction) (rate(gen_ai_client_token_usage_total[5m])) * 60', '{{direction}}')]),
  panel('timeseries', 'Model call latency p95 by step', 12, 42, 6, 7, [q('histogram_quantile(0.95, sum by (le, node) (rate(gen_ai_client_operation_duration_seconds_bucket[5m])))', '{{node}}')], { fieldConfig: { defaults: { unit: 's' }, overrides: [] } }),
  panel('stat', 'Estimated cost per agent run (USD, 1h)', 18, 42, 6, 7, [q('sum(increase(faro_ai_agent_cost_USD_sum[1h])) / clamp_min(sum(increase(faro_ai_agent_cost_USD_count[1h])), 1)')], { fieldConfig: { defaults: { unit: 'currencyUSD', decimals: 6 }, overrides: [] } }),
  // Error budget over the 30-day SLO window (step 22, UC-177): how much of the 0.5% is left and how long it lasts at the current rate. / Presupuesto de error en la ventana de 30 días (paso 22).
  row('Error budget · SLO-1, 30 days', 49),
  panel('stat', 'Error budget remaining (30d)', 0, 50, 6, 6, [q(`1 - ${ERR('30d')} / 0.005`)], { fieldConfig: { defaults: { unit: 'percentunit', decimals: 1, min: 0, max: 1, thresholds: { mode: 'absolute', steps: [{ color: 'red', value: null }, { color: 'orange', value: 0.25 }, { color: 'green', value: 0.5 }] } }, overrides: [] } }),
  panel('stat', 'Hours until the budget is gone at the 1h burn rate', 6, 50, 6, 6, [q(`720 * clamp_min(1 - ${ERR('30d')} / 0.005, 0) / clamp_min(${ERR('1h')} / 0.005, 0.001)`)], { fieldConfig: { defaults: { unit: 'h', decimals: 1, thresholds: { mode: 'absolute', steps: [{ color: 'red', value: null }, { color: 'orange', value: 24 }, { color: 'green', value: 168 }] } }, overrides: [] } }),
  panel('timeseries', 'Budget spent (1 = all of it)', 12, 50, 12, 6, [q(`${ERR('30d')} / 0.005`, 'spent, 30d window')], { fieldConfig: { defaults: { unit: 'percentunit', min: 0 }, overrides: [] } }),
];
fs.writeFileSync('grafana/dashboards/faro.json', JSON.stringify({ uid: 'faro-overview', title: 'Faro · overview and SLOs', tags: ['faro'], timezone: 'browser', schemaVersion: 39, version: 1, refresh: '10s', time: { from: 'now-30m', to: 'now' }, panels }, null, 2));
