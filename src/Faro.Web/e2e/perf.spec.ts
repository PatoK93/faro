import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { test } from '@playwright/test';

// UC-160 / NFR-80: k6 (perf/load.js) against the system this config starts. A breached threshold makes k6 exit 99, this test fails and so does the pipeline.
// Off unless FARO_E2E_PERF=1. k6 runs in a container (free). / k6 contra el sistema que levanta esta config; un umbral superado hace fallar el pipeline.
test.skip(process.env.FARO_E2E_PERF !== '1', 'set FARO_E2E_PERF=1 to run the k6 load test');

test('k6 thresholds hold (no failed request, p95 under 500 ms)', async () => {
  test.setTimeout(300_000);
  // Docker Desktop on Windows: host networking is the Linux VM, so the API (a Windows process) is reached by host.docker.internal; Keycloak publishes its port there. / En Windows la API se alcanza por host.docker.internal.
  const api = process.platform === 'win32' ? 'host.docker.internal' : 'localhost';
  const script = readFileSync(resolve(__dirname, '../../../perf/load.js'));
  // No shell: the script goes in through stdin. / Sin shell: el script entra por stdin.
  execFileSync(
    'docker',
    ['run', '--rm', '-i', '--network', 'host', '-e', `API=http://${api}:5080`, '-e', 'KC=http://localhost:8180', '-e', 'VUS=10', '-e', 'DURATION=20s', 'grafana/k6', 'run', '-'],
    { input: script, stdio: ['pipe', 'inherit', 'inherit'] },
  );
});
