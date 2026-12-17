import { expect, test } from '@playwright/test';
import { loginAs } from './auth';

// NFR-88, FE-15, UC-168: the static site sends the security headers and its own code never breaks the CSP.
// NFR-88, FE-15, UC-168: el sitio estático manda las cabeceras de seguridad y su propio código no rompe la CSP.
// Only meaningful against the nginx image (compose): `ng serve` sends none of these headers. security.yml runs it with playwright.nginx.config.ts.
// Solo tiene sentido contra la imagen con nginx (compose): `ng serve` no manda estas cabeceras.
test.describe('Security headers of the front (step 21)', () => {
  test.skip(
    !process.env.FARO_E2E_NGINX,
    'needs the nginx image: set FARO_E2E_NGINX=1 and run with playwright.nginx.config.ts',
  );

  test('every kind of response carries the headers and the CSP forbids inline scripts', async ({
    request,
  }) => {
    for (const path of ['/', '/espacios', '/main-nonexistent.js']) {
      const res = await request.get(path);
      const h = res.headers();
      expect(h['x-content-type-options'], path).toBe('nosniff');
      expect(h['x-frame-options'], path).toBe('DENY');
      expect(h['referrer-policy'], path).toBe('no-referrer');
      expect(h['permissions-policy'], path).toContain('camera=()');
      expect(h['cross-origin-opener-policy'], path).toBe('same-origin');
      const csp = h['content-security-policy'];
      expect(csp, path).toContain("script-src 'self'");
      expect(csp, path).not.toMatch(/script-src[^;]*'unsafe-(inline|eval)'/);
      expect(csp, path).toContain("frame-ancestors 'none'");
      expect(csp, path).toContain("object-src 'none'");
    }
  });

  test('sign in and a screen with data run with no CSP violation', async ({ page }) => {
    const violations: string[] = [];
    await page.addInitScript(() => {
      document.addEventListener('securitypolicyviolation', (e) =>
        ((window as unknown as { __csp: string[] }).__csp ??= []).push(
          `${e.violatedDirective} ${e.blockedURI}`,
        ),
      );
    });
    page.on(
      'console',
      (m) => m.text().includes('Content Security Policy') && violations.push(m.text()),
    );
    await loginAs(page, 'ana', '/espacios');
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
    const inPage = await page.evaluate(
      () => (window as unknown as { __csp?: string[] }).__csp ?? [],
    );
    expect([...violations, ...inPage]).toEqual([]);
  });
});
