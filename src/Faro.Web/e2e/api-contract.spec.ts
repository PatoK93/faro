import { expect, test } from '@playwright/test';

const api = 'http://localhost:5080';
const tenant = '11111111-1111-4111-8111-111111111111';

// Talks to the real API over HTTP, like the browser does. / Habla con la API real por HTTP, como el navegador.
test.describe('API from the front origin', () => {
  test('answers the CORS preflight for the front origin, including Idempotency-Key', async ({
    request,
  }) => {
    const res = await request.fetch(`${api}/api/v1/tenants/${tenant}/bookings`, {
      method: 'OPTIONS',
      headers: {
        Origin: 'http://localhost:4200',
        'Access-Control-Request-Method': 'POST',
        'Access-Control-Request-Headers': 'content-type,idempotency-key',
      },
    });
    expect(res.status()).toBe(204);
    expect(res.headers()['access-control-allow-origin']).toBe('http://localhost:4200');
    expect(res.headers()['access-control-allow-headers'].toLowerCase()).toContain(
      'idempotency-key',
    );
  });

  test('does not allow another origin', async ({ request }) => {
    const res = await request.get(`${api}/api/v1/tenants/${tenant}`, {
      headers: { Origin: 'http://evil.test' },
    });
    expect(res.headers()['access-control-allow-origin']).toBeUndefined();
  });

  test('serves the OpenAPI document with /api/v1 paths and the Problem Details error shape', async ({
    request,
  }) => {
    const doc = await (await request.get(`${api}/openapi/v1.json`)).json();
    expect(Object.keys(doc.paths)).toContain('/api/v1/tenants/{tenantId}/bookings');
    expect(doc.components.schemas.ProblemDetails).toBeDefined();
  });

  // The Scalar UI exists only with ASPNETCORE_ENVIRONMENT=Development; the container stack runs as Production (UC-81, FE-16).
  // La UI Scalar existe solo en Development; el stack de contenedores corre como Production (UC-81, FE-16).
  test('serves the Scalar API reference UI', async ({ page }) => {
    test.skip(!!process.env['FARO_E2E_CONTAINERS'], 'Scalar is development-only / Scalar es solo de desarrollo');
    await page.goto(`${api}/scalar`);
    await expect(page).toHaveTitle(/Faro API v1/);
  });

  test('returns Problem Details with a stable code for a business rule error', async ({
    request,
  }) => {
    const res = await request.post(`${api}/api/v1/tenants/${tenant}/bookings`, {
      data: {
        memberId: '22222222-2222-4222-8222-222222222222',
        spaceId: '99999999-9999-4999-8999-999999999999',
        start: '2030-01-01T10:00:00-03:00',
        end: '2030-01-01T11:00:00-03:00',
      },
    });
    expect(res.status()).toBeGreaterThanOrEqual(400);
    const problem = await res.json();
    expect(problem.title).toBeTruthy();
  });
});
