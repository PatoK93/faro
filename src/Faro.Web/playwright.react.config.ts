import { defineConfig, devices } from '@playwright/test';
import { webServers } from './playwright.servers';

/**
 * End-to-end for the React front (step 23): the real browser drives the real React app (web-react/) against the same real API, Keycloak, Billing and faro-ai the Angular front uses.
 * It lives here, next to the Angular runner, so the Angular specs and the React ones share ONE copy of Playwright.
 * Punta a punta del front React: el navegador real maneja la app React contra la misma API, Keycloak, Facturación y faro-ai reales que usa Angular. Vive acá, junto al
 * runner de Angular, para que los specs de los dos fronts compartan UNA copia de Playwright.
 * Project "shared" runs the Angular booking, a11y and assistant specs untouched against React (same screens, labels and test ids); project "react" (e2e-react/) adds
 * login, errors and FE-27 (both fronts show the same bookings), so the Angular dev server runs too.
 * Run / Correr: npx playwright test -c playwright.react.config.ts   (or / o tools/e2e-containers.sh react)
 */
process.env.FARO_E2E_ORIGIN = 'http://localhost:4300';

export default defineConfig({
  fullyParallel: false,
  workers: 1,
  retries: 0,
  expect: { timeout: Number(process.env.FARO_E2E_EXPECT_MS ?? 5000) },
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report-react' }]],
  outputDir: 'test-results-react',
  use: { baseURL: 'http://localhost:4300', trace: 'retain-on-failure', screenshot: 'only-on-failure' },
  projects: [
    {
      name: 'shared',
      testDir: './e2e',
      testMatch: ['booking-flow.spec.ts', 'a11y.spec.ts', 'assistant.spec.ts', 'web-vitals.spec.ts'],
      use: { ...devices['Desktop Chrome'] },
    },
    // Runs after "shared" so there are bookings to compare (FE-27). / Corre después de "shared" para que haya reservas que comparar (FE-27).
    { name: 'react', testDir: './e2e-react', dependencies: ['shared'], use: { ...devices['Desktop Chrome'] } },
  ],
  // With FARO_E2E_CONTAINERS=1 the whole system already runs in containers (tools/e2e-containers.sh): Playwright must not start its own copies. If one of them was not answering at that instant, Playwright launched a rival process (ng serve, dotnet run, a second Keycloak) that fought the container for its port and dropped connections: the random first-test failures (TD-86).
  // Con FARO_E2E_CONTAINERS=1 todo el sistema ya corre en contenedores: Playwright no debe levantar copias propias. Si una no respondía en ese instante, lanzaba un proceso rival que peleaba el puerto con el contenedor y cortaba conexiones: las fallas al azar de los primeros tests (TD-86).
  webServer: process.env['FARO_E2E_CONTAINERS'] ? undefined : [
    // Containers the Angular run left up (Keycloak, faro-ai) are reused, not an error. / Los contenedores que dejó la corrida de Angular (Keycloak, faro-ai) se reusan.
    ...webServers.map((w) => ({ ...w, reuseExistingServer: true })),
    {
      command: 'npx vite --port 4300 --strictPort',
      cwd: '../../web-react',
      url: 'http://localhost:4300',
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
  ],
});
