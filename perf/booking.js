// Booking load (UC-115): create and confirm bookings so the saga (API, outbox, Service Bus, Billing, SQL) shows up in traces and metrics, and read p95/p99 against SLO-2.
// Carga de reservas (UC-115): crea y confirma reservas para que la saga aparezca en trazas y métricas, y leer p95/p99 contra SLO-2.
// Run / Correr:  docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=10 -e DURATION=60s grafana/k6 run - < perf/booking.js
import http from 'k6/http';
import encoding from 'k6/encoding';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const API = __ENV.API || 'http://localhost:5080';
const KC = __ENV.KC || 'http://localhost:8180';
const created = new Counter('bookings_created');

// 201, 409 (slot taken) and 422 (business rule) are valid answers under load; only 5xx and timeouts are failures. / Son respuestas válidas; solo 5xx y timeouts fallan.
http.setResponseCallback(http.expectedStatuses({ min: 200, max: 299 }, 409, 422));

export const options = {
  scenarios: {
    bookings: { executor: 'constant-vus', vus: Number(__ENV.VUS || 10), duration: __ENV.DURATION || '60s' },
  },
  thresholds: {
    http_req_failed: [{ threshold: 'rate<0.005', abortOnFail: true, delayAbortEval: '10s' }], // SLO-1: 99.5% without 5xx
    'http_req_duration{name:create_booking}': ['p(95)<300', 'p(99)<1000'], // SLO-2
  },
  summaryTrendStats: ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
};

function login() {
  const res = http.post(`${KC}/realms/faro/protocol/openid-connect/token`, {
    client_id: 'faro-tests',
    grant_type: 'password',
    username: __ENV.KC_USER || 'ana',
    password: 'Faro-demo-2026!', // synthetic, dev realm only / sintética, solo realm de desarrollo
  });
  const token = res.json('access_token');
  const claims = JSON.parse(encoding.b64decode(token.split('.')[1], 'rawurl', 's'));
  return { token, claims, at: Date.now() };
}

export function setup() {
  const { token, claims } = login();
  const headers = { Authorization: `Bearer ${token}` };
  const spaces = http.get(`${API}/api/v1/tenants/${claims.tenant_id}/spaces?pageSize=50`, { headers }).json('items');
  return { tenant: claims.tenant_id, member: claims.member_id, spaces: spaces.filter((s) => s.type === 'MeetingRoom' || s.type === 'PhoneBooth').map((s) => s.id) };
}

// The access token lives 5 minutes: each VU renews it every 4, or a long run would turn into 401s and then 429s from the anonymous rate limit.
// El token de acceso dura 5 minutos: cada VU lo renueva cada 4, o una corrida larga terminaría en 401 y luego 429 del límite anónimo.
let session = null;

export default function (d) {
  if (session === null || Date.now() - session.at > 240000) session = login();
  const headers = { Authorization: `Bearer ${session.token}`, 'Content-Type': 'application/json' };
  const base = `${API}/api/v1/tenants/${d.tenant}`;
  const space = d.spaces[Math.floor(Math.random() * d.spaces.length)];
  // A random hour in the next 55 days (BR-05 allows 60) so runs rarely collide. / Una hora al azar en los próximos 55 días (BR-05 permite 60).
  const when = new Date(Date.now() + (2 + Math.floor(Math.random() * 53)) * 86400000);
  const hour = 10 + Math.floor(Math.random() * 7);
  const pad = (n) => String(n).padStart(2, '0');
  const at = (h) => `${when.getUTCFullYear()}-${pad(when.getUTCMonth() + 1)}-${pad(when.getUTCDate())}T${pad(h)}:00:00-03:00`;
  const r = http.post(`${base}/bookings`, JSON.stringify({ memberId: d.member, spaceId: space, start: at(hour), end: at(hour + 1) }), {
    headers: { ...headers, 'Idempotency-Key': `${__VU}-${__ITER}-${Date.now()}` },
    tags: { name: 'create_booking' },
  });
  if (r.status === 201) {
    created.add(1);
    const c = http.post(`${base}/bookings/${r.json('id')}/confirm`, null, { headers, tags: { name: 'confirm_booking' } });
    check(c, { 'confirm 202': (x) => x.status === 202 });
  }
}
