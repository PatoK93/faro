import { expect } from '@playwright/test';
import { test } from './auth';

// Core Web Vitals measured in the real browser, signed in, on each screen (step 23 gap, NFR-107): LCP, CLS and an INP proxy, with the "good" thresholds of web.dev as budgets.
// It runs against both fronts (the React config reuses this spec). Lighthouse is not used: every screen sits behind the OIDC login, so it would only audit Keycloak's page;
// this reads the same browser APIs (PerformanceObserver) that Lighthouse and CrUX read.
// Core Web Vitals medidas en el navegador real, con sesión, en cada pantalla (hueco del paso 23, NFR-107): LCP, CLS y un sustituto de INP, con los umbrales "good" de web.dev
// como presupuesto. Corre contra los dos fronts. No se usa Lighthouse: todas las pantallas están detrás del login OIDC y solo auditaría la página de Keycloak;
// esto lee las mismas APIs del navegador (PerformanceObserver) que leen Lighthouse y CrUX.
const BUDGET = { lcpMs: 2500, cls: 0.1, inpMs: 200 };

interface Vitals {
  lcp: number;
  cls: number;
  inp: number;
}

declare global {
  interface Window {
    __vitals: Vitals;
  }
}

for (const [name, path] of [
  ['spaces', '/espacios'],
  ['availability', '/disponibilidad'],
  ['my bookings', '/mis-reservas'],
] as const) {
  test(`${name} stays inside the Web Vitals budget`, async ({ page }) => {
    // Installed before the page scripts: every full load below starts observing at once. / Se instala antes de los scripts: cada carga completa observa desde el inicio.
    await page.addInitScript(() => {
      const v = { lcp: 0, cls: 0, inp: 0 };
      window.__vitals = v;
      const watch = (type: string, init: PerformanceObserverInit, onEntry: (e: PerformanceEntry) => void) => {
        try {
          new PerformanceObserver((list) => list.getEntries().forEach(onEntry)).observe({ type, buffered: true, ...init });
        } catch {
          // an unsupported entry type just stays at 0 / un tipo no soportado queda en 0
        }
      };
      watch('largest-contentful-paint', {}, (e) => (v.lcp = e.startTime));
      watch('layout-shift', {}, (e) => {
        const shift = e as PerformanceEntry & { value: number; hadRecentInput: boolean };
        if (!shift.hadRecentInput) v.cls += shift.value;
      });
      watch('event', { durationThreshold: 16 } as PerformanceObserverInit, (e) => (v.inp = Math.max(v.inp, e.duration)));
    });

    await page.goto(path);
    await page.getByRole('heading', { level: 1 }).waitFor();
    await page.waitForLoadState('networkidle');
    // One real interaction so the INP proxy has an event to measure. / Una interacción real para que el sustituto de INP tenga qué medir.
    await page.getByRole('heading', { level: 1 }).click();
    await page.keyboard.press('Tab');

    const v = await page.evaluate(() => window.__vitals);
    expect(v.lcp, 'LCP (ms)').toBeGreaterThan(0);
    expect(v.lcp, 'LCP (ms)').toBeLessThanOrEqual(BUDGET.lcpMs);
    expect(v.cls, 'CLS').toBeLessThanOrEqual(BUDGET.cls);
    expect(v.inp, 'INP proxy (ms)').toBeLessThanOrEqual(BUDGET.inpMs);
    test.info().annotations.push({ type: 'web-vitals', description: JSON.stringify(v) });
  });
}
