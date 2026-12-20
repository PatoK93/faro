import { defineConfig, devices } from '@playwright/test';
import { webServers } from './playwright.servers';

/**
 * End-to-end: the real browser drives the real Angular app, which calls the real .NET API (SQL Server, seeded).
 * Punta a punta: el navegador real maneja la app Angular real, que llama a la API .NET real (SQL Server, con semilla).
 * Tests share the API state, so they run in order with one worker and use different slots.
 * Los tests comparten el estado de la API: corren en orden con un worker y usan franjas distintas.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  // A real local model needs far more than 5 s per answer: FARO_E2E_EXPECT_MS raises the assertion wait for that opt-in run (step 15B). / Un modelo local real necesita mucho más de 5 s: FARO_E2E_EXPECT_MS sube la espera de las aserciones en esa corrida opt-in.
  expect: { timeout: Number(process.env.FARO_E2E_EXPECT_MS ?? 5000) },
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://localhost:4200',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  // With FARO_E2E_CONTAINERS=1 the whole system already runs in containers (tools/e2e-containers.sh): Playwright must not start its own copies. If one of them was not answering at that instant, Playwright launched a rival process (ng serve, dotnet run, a second Keycloak) that fought the container for its port and dropped connections: the random first-test failures (TD-86).
  // Con FARO_E2E_CONTAINERS=1 todo el sistema ya corre en contenedores: Playwright no debe levantar copias propias. Si una no respondía en ese instante, lanzaba un proceso rival que peleaba el puerto con el contenedor y cortaba conexiones: las fallas al azar de los primeros tests (TD-86).
  webServer: process.env['FARO_E2E_CONTAINERS'] ? undefined : webServers,
});
