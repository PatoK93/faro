import { defineConfig, devices } from '@playwright/test';
import { randomBytes } from 'node:crypto';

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
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://localhost:4200',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    {
      // Keycloak, the identity provider (step 10, tools/keycloak/docker-compose.yml). The admin password is made up per run and never stored.
      // Keycloak, el proveedor de identidad (paso 10, tools/keycloak/docker-compose.yml). La contraseña de admin se inventa por corrida y nunca se guarda.
      command: 'docker compose -f ../../tools/keycloak/docker-compose.yml up',
      url: 'http://localhost:8180/realms/faro/.well-known/openid-configuration',
      env: {
        KC_ADMIN_PASSWORD:
          process.env.KC_ADMIN_PASSWORD ?? `e2e-${randomBytes(16).toString('hex')}`,
      },
      reuseExistingServer: !process.env.CI,
      timeout: 180_000,
    },
    {
      // Billing is its own process (step 9): the API only asks it to charge through the Service Bus emulator (tools/servicebus/docker-compose.yml).
      // Facturación es su propio proceso (paso 9): la API solo le pide cobrar a través del emulador de Service Bus (tools/servicebus/docker-compose.yml).
      command:
        'dotnet run --project ../../services/Faro.Billing.Service --no-launch-profile --urls http://localhost:5090',
      url: 'http://localhost:5090/health/live',
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ConnectionStrings__Billing: `${process.env.FARO_E2E_SQL ?? 'Server=localhost;Integrated Security=true;TrustServerCertificate=true'};Database=FaroBillingE2E_${Date.now()}`,
        ...(process.env.FARO_E2E_SERVICEBUS
          ? { Messaging__ServiceBusConnectionString: process.env.FARO_E2E_SERVICEBUS }
          : {}),
      },
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
    {
      command: 'dotnet run --project ../Faro.Api --no-launch-profile --urls http://localhost:5080',
      url: 'http://localhost:5080/openapi/v1.json',
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        RateLimiting__PermitLimit: '100000',
        // A fresh database per run (the API migrates and seeds it at startup), so runs never see each other's bookings.
        // Una base nueva por corrida (la API la migra y siembra al arrancar): las corridas no ven reservas de otras.
        ConnectionStrings__Faro: `${process.env.FARO_E2E_SQL ?? 'Server=localhost;Integrated Security=true;TrustServerCertificate=true'};Database=FaroE2E_${Date.now()}`,
        ...(process.env.FARO_E2E_SERVICEBUS
          ? { Messaging__ServiceBusConnectionString: process.env.FARO_E2E_SERVICEBUS }
          : {}),
        // Assistant (step 15): deterministic provider and in-memory vectors, no model needed. / Asistente (paso 15): proveedor determinista y vectores en memoria, sin modelo.
        Ai__Enabled: 'true',
        Ai__Provider: 'Fake',
        Redis__Enabled: 'true',
        Redis__ConnectionString:
          process.env.FARO_E2E_REDIS ?? '127.0.0.1:6379,abortConnect=false,connectTimeout=3000',
      },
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
