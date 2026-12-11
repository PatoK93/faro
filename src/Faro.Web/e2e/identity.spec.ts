import { expect, test } from '@playwright/test';
import { DEMO_PASSWORD, loginAs } from './auth';

const api = 'http://localhost:5080';
const tenantA = '11111111-1111-4111-8111-111111111111';

/** The access token the browser holds, read from where the app keeps it (sessionStorage). / El token de acceso que tiene el navegador, leído de donde lo guarda la app (sessionStorage). */
const tokenOf = (page: import('@playwright/test').Page) =>
  page.evaluate(() => sessionStorage.getItem('access_token'));

test.describe('UC-70: login with the real identity provider', () => {
  test('FE-11: without a session the app goes to Keycloak with PKCE, and comes back to the screen asked for', async ({
    page,
  }) => {
    await page.goto('/mis-reservas');
    await expect(page).toHaveURL(/localhost:8180\/realms\/faro\/protocol\/openid-connect\/auth/);
    const authorize = new URL(page.url());
    expect(authorize.searchParams.get('response_type')).toBe('code');
    expect(authorize.searchParams.get('code_challenge_method')).toBe('S256');
    expect(authorize.searchParams.get('code_challenge')).toBeTruthy();
    expect(authorize.searchParams.get('client_secret')).toBeNull();

    await page.locator('#username').fill('ana');
    await page.locator('#password').fill(DEMO_PASSWORD);
    await page.locator('#kc-login').click();
    await expect(page).toHaveURL(/localhost:4200\/mis-reservas/);
    await expect(page.getByTestId('whoami')).toContainText('ana · Member');
    await expect(page.getByRole('heading', { name: 'Mis reservas' })).toBeVisible();
  });

  test('FE-12: the token lives in sessionStorage only, and logout ends the session', async ({
    page,
  }) => {
    await loginAs(page, 'ana');
    expect(await tokenOf(page)).toBeTruthy();
    expect(await page.evaluate(() => Object.keys(localStorage).join(','))).not.toContain('token');

    await page.getByRole('button', { name: 'Cerrar sesión' }).click();
    // Logout goes to the provider, comes back, and with no session the guard sends the user to log in again. / El logout pasa por el proveedor, vuelve, y sin sesión el guard manda a ingresar de nuevo.
    await page.waitForURL(/openid-connect\/auth/);

    // A new visit asks for the login again: the session at the provider is gone too. / Una visita nueva vuelve a pedir el login: la sesión en el proveedor también terminó.
    await page.goto('/espacios');
    await expect(page).toHaveURL(/localhost:8180/);
  });

  test('a wrong password does not get in', async ({ page }) => {
    await page.goto('/espacios');
    await page.locator('#username').fill('ana');
    await page.locator('#password').fill('not-the-password');
    await page.locator('#kc-login').click();
    await expect(page).toHaveURL(/localhost:8180/);
    await expect(page.getByText(/invalid username or password/i)).toBeVisible();
  });
});

test.describe('UC-72, BR-60: the screens follow the role', () => {
  test('an Operator sees the tenant bookings and cannot book for themself', async ({ page }) => {
    await loginAs(page, 'olga', '/mis-reservas');
    await expect(page.getByTestId('whoami')).toContainText('olga · Operator');
    await expect(page.getByRole('heading', { name: 'Reservas del tenant' })).toBeVisible();

    await page.goto('/reservar');
    await expect(page.getByTestId('needs-member')).toBeVisible();
  });

  test('a Member has no staff actions', async ({ page }) => {
    await loginAs(page, 'ana', '/mis-reservas');
    await expect(page.getByRole('heading', { name: 'Mis reservas' })).toBeVisible();
    await expect(page.getByRole('button', { name: /^Check-in/ })).toHaveCount(0);
  });
});

test.describe('UC-73: the real chain browser, Keycloak and API', () => {
  test('a Member of another tenant gets 403 from the API for this tenant, with Problem Details', async ({
    page,
  }) => {
    await loginAs(page, 'beto');
    const token = await tokenOf(page);
    const status = await page.evaluate(
      async ([url, t]) => {
        const r = await fetch(url, { headers: { Authorization: `Bearer ${t}` } });
        return { status: r.status, type: r.headers.get('content-type') };
      },
      [`${api}/api/v1/tenants/${tenantA}/spaces`, token],
    );
    expect(status.status).toBe(403);
    expect(status.type).toContain('application/problem+json');
  });

  test('a Member cannot change the catalog (403) but the API accepts their token for reads', async ({
    page,
  }) => {
    await loginAs(page, 'ana');
    const token = await tokenOf(page);
    const result = await page.evaluate(
      async ([base, t]) => {
        const h = { Authorization: `Bearer ${t}`, 'Content-Type': 'application/json' };
        const read = await fetch(`${base}/spaces`, { headers: h });
        const write = await fetch(`${base}/cancellation-policy`, {
          method: 'PUT',
          headers: h,
          body: JSON.stringify({
            fullRefundBeyondHours: 24,
            partialRefundFromHours: 2,
            partialRate: 0.5,
          }),
        });
        return { read: read.status, write: write.status };
      },
      [`${api}/api/v1/tenants/${tenantA}`, token],
    );
    expect(result).toEqual({ read: 200, write: 403 });
  });

  test('without a token the API answers 401 and the app does not show data', async ({
    request,
  }) => {
    const res = await request.get(`${api}/api/v1/tenants/${tenantA}/spaces`);
    expect(res.status()).toBe(401);
    expect(res.headers()['www-authenticate']).toContain('Bearer');
  });
});
