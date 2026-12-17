import { defineConfig, devices } from '@playwright/test';

/**
 * Front security headers against the whole system already running in containers (deploy/compose), with no web servers of its own (UC-168, NFR-88).
 * Cabeceras de seguridad del front contra el sistema ya corriendo en contenedores, sin levantar servidores propios.
 * Run / Correr: FARO_E2E_NGINX=1 npx playwright test -c playwright.nginx.config.ts
 */
export default defineConfig({
  testDir: './e2e',
  testMatch: 'security-headers.spec.ts',
  workers: 1,
  reporter: [['list']],
  use: { baseURL: 'http://localhost:4200', trace: 'retain-on-failure' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
