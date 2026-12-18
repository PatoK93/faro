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
  // A real local model needs far more than 5 s per answer: FARO_E2E_EXPECT_MS raises the assertion wait for that opt-in run (step 15B). / Un modelo local real necesita mucho más de 5 s: FARO_E2E_EXPECT_MS sube la espera de las aserciones en esa corrida opt-in.
  expect: { timeout: Number(process.env.FARO_E2E_EXPECT_MS ?? 5000) },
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
      stdout: 'pipe', // service logs in the CI output, to diagnose a stuck payment / logs del servicio en la salida del CI
      stderr: 'pipe',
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
      command: 'dotnet run --project ../Faro.Api --no-launch-profile --urls ' + (process.env.CI ? 'http://0.0.0.0:5080' : 'http://localhost:5080'),
      url: 'http://localhost:5080/openapi/v1.json',
      stdout: 'pipe',
      stderr: 'pipe',
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        RateLimiting__PermitLimit: '100000',
        // A fresh database per run (the API migrates and seeds it at startup), so runs never see each other's bookings.
        // Una base nueva por corrida (la API la migra y siembra al arrancar): las corridas no ven reservas de otras.
        ConnectionStrings__Faro: `${process.env.FARO_E2E_SQL ?? 'Server=localhost;Integrated Security=true;TrustServerCertificate=true'};Database=FaroE2E_${Date.now()}`,
        ...(process.env.FARO_E2E_SERVICEBUS
          ? { Messaging__ServiceBusConnectionString: process.env.FARO_E2E_SERVICEBUS }
          : {}),
        // Assistant (step 15B): the API asks faro-ai (below), which runs the deterministic provider with in-memory vectors: no model needed. The service key is the Development one both share.
        // Asistente (paso 15B): la API le pregunta a faro-ai (abajo), que corre el proveedor determinista con vectores en memoria: sin modelo. La clave de servicio es la de Development que comparten.
        Ai__Enabled: 'true',
        Ai__ServiceUrl: 'http://localhost:5100',
        Redis__Enabled: 'true',
        Redis__ConnectionString:
          process.env.FARO_E2E_REDIS ?? '127.0.0.1:6379,abortConnect=false,connectTimeout=3000',
      },
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
    {
      // faro-ai (step 15B) runs ONLY in a container: the image build runs its ruff, mypy and pytest first. It reads the availability from the API on the host.
      // faro-ai corre SOLO en un contenedor: el build de la imagen corre antes ruff, mypy y pytest. Lee la disponibilidad de la API en el host.
      command:
        'docker build -q -f ../../deploy/docker/Ai.Dockerfile -t faro-ai:e2e ../.. && docker run --rm --name faro-ai-e2e -p 5100:5100 --add-host host.docker.internal:host-gateway -e FARO_AI_PROVIDER=Fake -e FARO_AI_SERVICE_KEY=dev-only-key-not-a-secret-0001 -e FARO_AI_API_BASE_URL=http://host.docker.internal:5080 faro-ai:e2e',
      url: 'http://localhost:5100/health/live',
      reuseExistingServer: !process.env.CI,
      timeout: 300_000,
    },
    {
      command: 'npx ng serve --port 4200',
      url: 'http://localhost:4200',
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
  ],
});
