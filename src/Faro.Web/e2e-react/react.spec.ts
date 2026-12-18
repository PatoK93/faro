import { expect, test } from '@playwright/test';
import { DEMO_PASSWORD, loginAs } from '../e2e/auth';

const KEYCLOAK = /localhost:8180\/realms\/faro\/protocol\/openid-connect\/auth/;

test.describe('UC-184: login with the real identity provider (React)', () => {
  test('FE-11: without a session the app goes to Keycloak with PKCE and comes back to the screen asked for', async ({ page }) => {
    await page.goto('/mis-reservas');
    await expect(page).toHaveURL(KEYCLOAK);
    const authorize = new URL(page.url());
    expect(authorize.searchParams.get('response_type')).toBe('code');
    expect(authorize.searchParams.get('code_challenge_method')).toBe('S256');
    expect(authorize.searchParams.get('client_secret')).toBeNull();

    await page.locator('#username').fill('ana');
    await page.locator('#password').fill(DEMO_PASSWORD);
    await page.locator('#kc-login').click();
    await expect(page).toHaveURL(/localhost:4300\/mis-reservas$/); // the code is gone from the address / el código ya no está en la dirección
    await expect(page.getByTestId('whoami')).toContainText('ana · Member');
    await expect(page.getByRole('heading', { name: 'Mis reservas' })).toBeVisible();
  });

  test('FE-30: the token lives in sessionStorage only, and logout ends the session', async ({ page }) => {
    await loginAs(page, 'ana');
    const where = await page.evaluate(() => ({
      session: Object.keys(sessionStorage).some((k) => k.startsWith('oidc.user:')),
      local: Object.keys(localStorage).join(','),
    }));
    expect(where.session).toBe(true);
    expect(where.local).not.toMatch(/oidc|token/i);

    await page.getByRole('button', { name: 'Cerrar sesión' }).click();
    await page.waitForURL(KEYCLOAK);
  });

  test('a wrong password does not get in', async ({ page }) => {
    await page.goto('/espacios');
    await page.locator('#username').fill('ana');
    await page.locator('#password').fill('not-the-password');
    await page.locator('#kc-login').click();
    await expect(page.locator('#input-error, .kc-feedback-text, [id*="error"]').first()).toBeVisible();
    await expect(page).toHaveURL(/localhost:8180/);
  });
});

test.describe('FE-28: errors of the API (React)', () => {
  test('an unreachable API is explained in plain language', async ({ page }) => {
    await loginAs(page, 'ana');
    await page.route('http://localhost:5080/**', (r) => r.abort());
    await page.goto('/espacios');
    await expect(page.getByRole('alert').first()).toContainText('Sin conexión con la API');
  });
});

test.describe('FE-27: both fronts show the same bookings', () => {
  test('the Angular and the React list of bookings of the same user match', async ({ browser }) => {
    const rowsOf = async (origin: string) => {
      const ctx = await browser.newContext({ baseURL: origin });
      const page = await ctx.newPage();
      process.env.FARO_E2E_ORIGIN = origin;
      await loginAs(page, 'ana', '/mis-reservas');
      await expect(page.getByRole('heading', { name: 'Mis reservas' })).toBeVisible();
      await expect(page.getByText('Cargando reservas…')).toHaveCount(0);
      const rows = await page.getByTestId('booking-row').evaluateAll((els) =>
        els.map((e) => (e.textContent ?? '').replace(/\s+/g, '')),
      );
      await ctx.close();
      return rows;
    };
    const angular = await rowsOf('http://localhost:4200');
    const react = await rowsOf('http://localhost:4300');
    process.env.FARO_E2E_ORIGIN = 'http://localhost:4300';
    expect(react.length).toBeGreaterThan(0);
    expect(react).toEqual(angular);
  });
});
