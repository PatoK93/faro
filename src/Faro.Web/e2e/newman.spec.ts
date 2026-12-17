import { execFileSync } from 'node:child_process';
import { resolve } from 'node:path';
import { test } from '@playwright/test';

// UC-165: the Postman collection (tests/postman) with Newman in a container, against the system this config starts. Off unless FARO_E2E_NEWMAN=1.
// La colección de Postman con Newman en un contenedor, contra el sistema que levanta esta config. Apagada salvo FARO_E2E_NEWMAN=1.
test.skip(process.env.FARO_E2E_NEWMAN !== '1', 'set FARO_E2E_NEWMAN=1 to run Newman');

test('Newman collection passes', async () => {
  test.setTimeout(300_000);
  // Same reason as perf.spec.ts for host.docker.internal on Windows. / Mismo motivo que en perf.spec.ts.
  const api = process.platform === 'win32' ? 'host.docker.internal' : 'localhost';
  const dir = resolve(__dirname, '../../../tests/postman');
  const password = 'Faro-demo-2026!'; // synthetic dev-realm user (tools/keycloak/make-realm.mjs) / usuario sintético del realm de desarrollo
  // No shell: every value is one argument, so nothing is interpreted. / Sin shell: cada valor es un argumento.
  execFileSync(
    'docker',
    [
      'run', '--rm', '--network', 'host', '-v', `${dir}:/etc/newman`, 'postman/newman', 'run', 'faro.postman_collection.json',
      '--env-var', `api=http://${api}:5080`, '--env-var', 'kc=http://localhost:8180', '--env-var', `password=${password}`,
    ],
    { stdio: 'inherit' },
  );
});
