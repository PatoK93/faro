import { randomBytes } from 'node:crypto';

/**
 * The processes every end-to-end run needs: Keycloak, Billing, the API, faro-ai and the Angular dev server. Shared by playwright.config.ts and by web-react/playwright.config.ts,
 * so the React front is tested against exactly the same system. No Playwright import here: two copies of Playwright in one run would clash.
 * Los procesos que necesita toda corrida de punta a punta. Compartido por playwright.config.ts y web-react/playwright.config.ts: el front React se prueba contra exactamente el mismo sistema.
 */
export const webServers = [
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
      command: 'dotnet run --project ../Faro.Api --no-launch-profile --urls ' + (process.env.CI ? 'http://0.0.0.0:5080' : 'http://localhost:5080'),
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
];
