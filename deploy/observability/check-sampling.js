// Gaps step 14 (UC-233, NFR-125): proves the collector's tail sampling and the exemplars against the running compose stack.
// Sends synthetic traces to the collector (OTLP/HTTP JSON): 100 fast OK, 10 with an error, 10 slow (600 ms). After the decision wait it asks Tempo, through
// Grafana's datasource proxy, which ones were kept: every error and every slow trace must be there, and roughly 10% of the fast ones (3 to 25 allowed).
// With -exemplars it also asks Prometheus for exemplars of the API latency histogram (needs the API up and some traffic): at least one must carry a trace id.
// Gaps paso 14 (UC-233, NFR-125): prueba el muestreo por cola del collector y los exemplars contra el stack de compose levantado.
// Manda trazas sintéticas al collector: 100 rápidas OK, 10 con error, 10 lentas (600 ms). Tras la espera de decisión le pregunta a Tempo, por el proxy de
// Grafana, cuáles quedaron: todas las de error y las lentas deben estar, y cerca del 10% de las rápidas (se aceptan 3 a 25).
// Con -exemplars además pide a Prometheus exemplars del histograma de latencia de la API (necesita la API arriba y algo de tráfico): al menos uno con trace id.
// Usage / Uso: node deploy/observability/check-sampling.js [-exemplars]
const crypto = require('crypto');

const COLLECTOR = process.env.FARO_COLLECTOR_URL || 'http://localhost:4318';
const GRAFANA = process.env.FARO_GRAFANA_URL || 'http://localhost:3000';
const AUTH = 'Basic ' + Buffer.from('admin:admin').toString('base64'); // local LGTM default, dev only / default del LGTM local, solo desarrollo
const hex = (n) => crypto.randomBytes(n).toString('hex');

function span(traceId, durationMs, error) {
  const end = BigInt(Date.now()) * 1000000n;
  const start = end - BigInt(durationMs) * 1000000n;
  return {
    resourceSpans: [{
      resource: { attributes: [{ key: 'service.name', value: { stringValue: 'faro-sampling-check' } }] },
      scopeSpans: [{
        scope: { name: 'faro.check' },
        spans: [{
          traceId, spanId: hex(8), name: 'GET /check', kind: 2,
          startTimeUnixNano: start.toString(), endTimeUnixNano: end.toString(),
          status: error ? { code: 2, message: 'boom' } : { code: 1 },
        }],
      }],
    }],
  };
}

async function send(body) {
  const r = await fetch(`${COLLECTOR}/v1/traces`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) });
  if (!r.ok) throw new Error(`collector answered ${r.status} / el collector respondió ${r.status}`);
}

async function kept(traceId) {
  const r = await fetch(`${GRAFANA}/api/datasources/proxy/uid/tempo/api/traces/${traceId}`, { headers: { authorization: AUTH } });
  return r.status === 200;
}

async function checkSampling() {
  const groups = { fast: [], error: [], slow: [] };
  for (let i = 0; i < 100; i++) groups.fast.push(hex(16));
  for (let i = 0; i < 10; i++) groups.error.push(hex(16));
  for (let i = 0; i < 10; i++) groups.slow.push(hex(16));
  for (const id of groups.fast) await send(span(id, 20, false));
  for (const id of groups.error) await send(span(id, 20, true));
  for (const id of groups.slow) await send(span(id, 600, false));
  console.log('120 traces sent, waiting for the decision (10 s) and ingestion / 120 trazas enviadas, esperando la decisión y la ingesta');
  await new Promise((r) => setTimeout(r, 25000));
  const count = async (ids) => (await Promise.all(ids.map(kept))).filter(Boolean).length;
  const result = { fast: await count(groups.fast), error: await count(groups.error), slow: await count(groups.slow) };
  console.log(`kept / conservadas: errors ${result.error}/10, slow ${result.slow}/10, fast ${result.fast}/100`);
  const ok = result.error === 10 && result.slow === 10 && result.fast >= 3 && result.fast <= 25;
  console.log(ok ? 'tail sampling OK / muestreo por cola OK' : 'tail sampling FAILED / muestreo por cola FALLÓ');
  return ok;
}

async function checkExemplars() {
  const end = Math.floor(Date.now() / 1000);
  const query = encodeURIComponent('http_server_request_duration_seconds_bucket{service_name="faro-api"}');
  const r = await fetch(`${GRAFANA}/api/datasources/proxy/uid/prometheus/api/v1/query_exemplars?query=${query}&start=${end - 900}&end=${end}`, { headers: { authorization: AUTH } });
  const body = await r.json();
  const withTrace = (body.data || []).flatMap((s) => s.exemplars || []).filter((e) => e.labels && (e.labels.trace_id || e.labels.traceID));
  console.log(`exemplars with a trace id / exemplars con trace id: ${withTrace.length}`);
  return withTrace.length > 0;
}

(async () => {
  let ok = await checkSampling();
  if (process.argv.includes('-exemplars')) ok = (await checkExemplars()) && ok;
  process.exit(ok ? 0 : 1);
})().catch((e) => { console.error(e.message); process.exit(1); });
