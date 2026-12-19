// Load against Faro through the Ingress (UC-84, UC-85). Free: k6 runs in a container. Logs in as a synthetic Member of the dev realm, then reads the catalog.
// Carga contra Faro a través del Ingress (UC-84, UC-85). Gratis: k6 corre en un contenedor. Ingresa como Member sintético del realm de desarrollo y lee el catálogo.
// Run / Correr:  docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=20 -e DURATION=90s grafana/k6 run - < perf/load.js
import http from 'k6/http';
import encoding from 'k6/encoding';
import { check, sleep } from 'k6';

const API = __ENV.API || 'http://localhost:5080';
const KC = __ENV.KC || 'http://localhost:8180';

export const options = {
  vus: Number(__ENV.VUS || 20),
  duration: __ENV.DURATION || '60s',
  // UC-85 / NFR-33: not one failed request. / Ni una request fallida.
  // NFR-80: a breached threshold makes k6 exit 99 and fails the pipeline. / Un umbral superado hace que k6 salga con 99 y falle el pipeline.
  thresholds: {
    http_req_failed: [{ threshold: 'rate==0', abortOnFail: true }],
    checks: ['rate==1'],
    http_req_duration: [{ threshold: 'p(95)<500', abortOnFail: true, delayAbortEval: '10s' }],
  },
};

export function setup() {
  const res = http.post(`${KC}/realms/faro/protocol/openid-connect/token`, {
    client_id: 'faro-tests',
    grant_type: 'password',
    username: __ENV.KC_USER || 'ana',
    password: 'Faro-demo-2026!', // synthetic, dev realm only / sintética, solo realm de desarrollo
  });
  const token = res.json('access_token');
  const claims = JSON.parse(encoding.b64decode(token.split('.')[1], 'rawurl', 's'));
  return { token, tenant: claims.tenant_id };
}

export default function (d) {
  const headers = { Authorization: `Bearer ${d.token}` };
  for (const path of ['spaces', 'plans']) {
    const r = http.get(`${API}/api/v1/tenants/${d.tenant}/${path}`, { headers });
    check(r, { [`${path} 200`]: (x) => x.status === 200 });
    if (r.status !== 200 && __ITER < 3) console.log(path, r.status, r.body);
  }
  // Pacing: the catalog is now served from the output cache (v0.26), so without a pause 20 VUs make 100k+ requests a minute and hit the 100000 rate limit (429). / Ritmo: el catálogo sale de la caché de salida (v0.26); sin pausa, 20 VUs hacen más de 100k requests por minuto y pegan contra el límite de 100000 (429).
  sleep(0.05);
}
