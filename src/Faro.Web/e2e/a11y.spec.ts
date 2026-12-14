import AxeBuilder from '@axe-core/playwright';
import { expect } from '@playwright/test';
import { test } from './auth';

// WCAG A/AA automated checks on every screen (the project rule: it must pass all AXE checks).
// Chequeos automáticos WCAG A/AA en cada pantalla (regla del proyecto: tiene que pasar todos los chequeos AXE).
for (const [name, path] of [
  ['spaces', '/espacios'],
  ['availability', '/disponibilidad'],
  ['new booking (empty)', '/reservar'],
  ['my bookings', '/mis-reservas'],
  ['assistant', '/asistente'],
] as const) {
  test(`${name} has no accessibility violations`, async ({ page }) => {
    await page.goto(path);
    await page.getByRole('heading', { level: 1 }).waitFor();
    await page.waitForLoadState('networkidle');
    const results = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
      .analyze();
    expect(
      results.violations,
      JSON.stringify(
        results.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => n.target) })),
      ),
    ).toEqual([]);
  });
}

// States with data: price breakdown, bookings table and the cancel panel (NFR-09). / Estados con datos: precio, tabla de reservas y panel de cancelación.
test('booking, bookings list and cancel panel have no accessibility violations', async ({
  page,
}) => {
  const scan = async () => {
    await page.waitForLoadState('networkidle');
    const r = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
      .analyze();
    expect(
      r.violations,
      JSON.stringify(r.violations.map((v) => ({ id: v.id, nodes: v.nodes.map((n) => n.target) }))),
    ).toEqual([]);
  };

  await page.goto('/disponibilidad');
  await page
    .getByRole('region', { name: 'Franjas de Room A' })
    .getByRole('link', { name: /^17:00 a .*reservar Room A$/ })
    .click();
  await expect(page).toHaveURL(/\/reservar\?/);
  await scan();

  await page.getByRole('button', { name: 'Reservar' }).click();
  await expect(page.getByRole('heading', { name: 'Reserva pendiente' })).toBeVisible();
  await scan();

  await page.goto('/mis-reservas');
  const row = page.getByTestId('booking-row').filter({ hasText: '17:00' });
  await expect(row).toBeVisible();
  await scan();

  await row.getByRole('button', { name: 'Cancelar Room A' }).click();
  await expect(page.getByTestId('refund-notice')).toBeVisible();
  await scan();
});
