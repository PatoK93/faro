import { test as base, Page } from '@playwright/test';

/** Synthetic realm users (tools/keycloak/make-realm.mjs): ana is a Member, olga an Operator, tomas a TenantAdmin, beto a Member of another tenant. / Usuarios sintéticos del realm: ana es Member, olga Operator, tomas TenantAdmin, beto Member de otro tenant. */
export const DEMO_PASSWORD = process.env.FARO_E2E_PASSWORD ?? 'Faro-demo-2026!';

/**
 * Logs in through the real Keycloak login page (authorization code + PKCE) and lands back on `startUrl`.
 * Ingresa por la página de login real de Keycloak (authorization code + PKCE) y vuelve a `startUrl`.
 */
export async function loginAs(page: Page, user: string, startUrl = '/espacios'): Promise<void> {
  await page.goto(startUrl);
  await page.locator('#username').fill(user);
  await page.locator('#password').fill(DEMO_PASSWORD);
  await page.locator('#kc-login').click();
  await page.waitForURL((u) => u.origin === (process.env.FARO_E2E_ORIGIN ?? 'http://localhost:4200'));
  await page.getByTestId('whoami').waitFor();
}

/** Every test starts signed in as ana (Member of the seeded tenant). / Cada test arranca con sesión de ana (Member del tenant de la semilla). */
export const test = base.extend({
  page: async ({ page }, use) => {
    await loginAs(page, 'ana');
    await use(page);
  },
});
