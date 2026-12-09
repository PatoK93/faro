import { defineConfig, devices } from '@playwright/test';

/**
 * End-to-end: the real browser drives the real Angular app, which calls the real .NET API (in-memory, seeded).
 * Punta a punta: el navegador real maneja la app Angular real, que llama a la API .NET real (en memoria, con semilla).
 * Tests share the API state, so they run in order with one worker and use different slots.
 * Los tests comparten el estado de la API: corren en orden con un worker y usan franjas distintas.
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://localhost:4200',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      command: 'dotnet run --project ../Faro.Api --no-launch-profile --urls http://localhost:5080',
      url: 'http://localhost:5080/openapi/v1.json',
      env: { ASPNETCORE_ENVIRONMENT: 'Development', RateLimiting__PermitLimit: '100000' },
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
    {
      command: 'npx ng serve --port 4200',
      url: 'http://localhost:4200',
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
  ],
});
