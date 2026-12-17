import { execFileSync } from 'node:child_process';
import { resolve } from 'node:path';
import { test } from '@playwright/test';

// UC-159: the .NET Playwright suite (tests/Faro.E2E) runs against the same system this config starts (front, API, Billing, Keycloak, faro-ai), so CI does not
// start everything twice. Off unless FARO_E2E_DOTNET=1; FARO_E2E_DOTNET_RUNS=20 repeats it to prove it is not flaky ("hecho cuando" of step 20).
// La suite Playwright .NET corre contra el mismo sistema que levanta esta config; apagada salvo FARO_E2E_DOTNET=1; FARO_E2E_DOTNET_RUNS=20 la repite para probar que no es inestable.
test.skip(process.env.FARO_E2E_DOTNET !== '1', 'set FARO_E2E_DOTNET=1 to run the .NET suite');

test('tests/Faro.E2E passes against the running system', async () => {
  const runs = Number(process.env.FARO_E2E_DOTNET_RUNS ?? 1);
  test.setTimeout(900_000 * runs);
  const project = resolve(__dirname, '../../../tests/Faro.E2E');
  const env = {
    ...process.env,
    FARO_E2E_DOTNET: '1',
    FARO_E2E_TRACES: resolve(__dirname, '../dotnet-traces'),
  };
  const opts = { cwd: project, env, stdio: 'inherit' } as const;
  execFileSync('dotnet', ['build', '-c', 'Release', '--nologo', '-v', 'q'], opts);
  execFileSync(
    process.platform === 'win32' ? 'powershell' : 'pwsh',
    ['-NoProfile', '-File', 'bin/Release/net10.0/playwright.ps1', 'install', 'chromium'],
    opts,
  );
  for (let i = 1; i <= runs; i++) {
    console.log(`.NET suite run ${i}/${runs}`);
    execFileSync('dotnet', ['test', '-c', 'Release', '--no-build'], opts);
  }
});
