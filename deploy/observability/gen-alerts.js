// Generates faro-alerting.yaml (UC-114). Run from deploy/observability: node gen-alerts.js. / Genera faro-alerting.yaml. Correr desde deploy/observability.
const fs = require('fs');
const BK = 'service_name="faro-api",http_route=~".*/bookings/?"';
const ERR = (w) => `(sum(rate(http_server_request_duration_seconds_count{${BK},http_response_status_code=~"5.."}[${w}])) or vector(0)) / sum(rate(http_server_request_duration_seconds_count{${BK}}[${w}]))`;
// Symptom: share of 5xx among requests NOT refused by the rate limiter (429 is excluded so a flood cannot dilute it). TD-50. / Síntoma: parte de 5xx entre pedidos que no son 429, así un diluvio no lo diluye.
const FAIL = (w) => `(sum(rate(http_server_request_duration_seconds_count{${BK},http_response_status_code=~"5.."}[${w}])) or vector(0)) / sum(rate(http_server_request_duration_seconds_count{${BK},http_response_status_code!="429"}[${w}]))`;
const P95 = (w) => `histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{${BK},http_request_method="POST"}[${w}])))`;
const RUNBOOK = { 'faro-slo1-fast-burn': 'slo-1-fast-burn', 'faro-slo1-slow-burn': 'slo-1-slow-burn', 'faro-slo2-latency': 'slo-2-latency', 'faro-api-failing': 'api-failing', 'faro-job-failed': 'job-failed' }; // step 22, UC-178: one runbook per alert / un runbook por alerta
// A background job that failed after its last retry (TD-68): any increase in 5 min and in 15 min. / Un trabajo que falló tras su último reintento.
const JOBS = (w) => `sum(increase(faro_jobs_failed_total[${w}]))`;
const rule = (uid, title, short, long, exprShort, exprLong, math, forM, labels, summary) => `      - uid: ${uid}
        title: '${title.replace(/'/g, "''")}'
        condition: C
        data:
          - refId: A
            relativeTimeRange: { from: 600, to: 0 }
            datasourceUid: prometheus
            model: { refId: A, instant: true, expr: '${exprShort}' }
          - refId: B
            relativeTimeRange: { from: 600, to: 0 }
            datasourceUid: prometheus
            model: { refId: B, instant: true, expr: '${exprLong}' }
          - refId: C
            datasourceUid: __expr__
            model: { refId: C, type: math, expression: '${math}', datasource: { type: __expr__, uid: __expr__ } }
        noDataState: OK
        execErrState: Error
        for: ${forM}
        labels: ${labels}
        annotations:
          summary: '${summary}'
          runbook: docs/ops/runbooks.md#${RUNBOOK[uid]}
`;
const out = `# SLO alerts as code (UC-114). Multi-window burn rate: both windows must burn, so a short blip does not page and a long-gone problem stops paging.
# Alertas de SLO como código (UC-114). Burn-rate en dos ventanas: deben quemar las dos, así un pico corto no avisa y un problema ya resuelto deja de avisar.
# SLO-1: availability >= 99.5% (error budget 0.5%) of the bookings API. SLO-2: p95 of create booking < 300 ms.
apiVersion: 1
groups:
  - orgId: 1
    name: faro-slo
    folder: Faro
    interval: 1m
    rules:
` +
rule('faro-slo1-fast-burn', 'SLO-1 fast burn (5m and 1h above 14.4x)', '5m', '1h', `${ERR('5m')} / 0.005`, `${ERR('1h')} / 0.005`, '$A > 14.4 && $B > 14.4', '2m', '{ severity: page, slo: availability }', 'Bookings API is spending the 0.5% error budget 14x too fast (5xx)') +
rule('faro-slo1-slow-burn', 'SLO-1 slow burn (30m and 6h above 6x)', '30m', '6h', `${ERR('30m')} / 0.005`, `${ERR('6h')} / 0.005`, '$A > 6 && $B > 6', '5m', '{ severity: ticket, slo: availability }', 'Bookings API is spending the error budget 6x too fast (5xx)') +
rule('faro-slo2-latency', 'SLO-2 p95 create booking above 300 ms (5m and 1h)', '5m', '1h', P95('5m'), P95('1h'), '$A > 0.3 && $B > 0.3', '5m', '{ severity: page, slo: latency }', 'p95 of POST bookings is above 300 ms in both windows') +
rule('faro-api-failing', 'API failing: over 50% of non-429 booking requests are 5xx (2m and 5m)', '2m', '5m', FAIL('2m'), FAIL('5m'), '$A > 0.5 && $B > 0.5', '2m', '{ severity: page, slo: availability, kind: symptom }', 'More than half of booking requests fail with 5xx, regardless of traffic volume or 429 floods') +
rule('faro-job-failed', 'Background job failed for good (5m and 15m)', '5m', '15m', JOBS('5m'), JOBS('15m'), '$A > 0 && $B > 0', '0m', '{ severity: ticket, kind: jobs }', 'A Hangfire job failed after its last retry: see the API logs / Un trabajo de Hangfire falló tras su último reintento');
+
''; fs.writeFileSync('grafana/faro-alerting.yaml', out);
