import { expect } from '@playwright/test';
import { loginAs, test } from './auth';

/**
 * FE-31 to FE-33 end to end: a member holds a booking, the operator puts the space under maintenance, relocates the booking to the other room, ends the maintenance and reads the monthly fees.
 * FE-31 a FE-33 de punta a punta: un miembro tiene una reserva, el operador pone el espacio en mantenimiento, reubica la reserva a la otra sala, termina el mantenimiento y lee las cuotas mensuales.
 */
test.describe('UC-211 to UC-217: maintenance and relocation (staff)', () => {
  test('relocates a booking when its room goes under maintenance', async ({ page, browser }) => {
    // Ana holds a pending booking of Room A at 12:00. / Ana tiene una reserva pendiente de Room A a las 12:00.
    await page.goto('/disponibilidad');
    const card = page.getByRole('region', { name: 'Franjas de Room A' });
    await card.getByRole('link', { name: /^12:00 a .*reservar Room A$/ }).click();
    await page.getByRole('button', { name: 'Reservar' }).click();
    await expect(page.getByRole('heading', { name: 'Reserva pendiente' })).toBeVisible();

    const ctx = await browser.newContext();
    const op = await ctx.newPage();
    try {
      await loginAs(op, 'olga', '/mantenimiento');
      await expect(op.getByRole('heading', { name: 'Mantenimiento y reubicación' })).toBeVisible();

      await op.getByRole('button', { name: 'Poner Room A en mantenimiento' }).click();
      await expect(op.getByTestId('notice')).toContainText('en mantenimiento');
      const marked = op.getByTestId('marked-row').filter({ hasText: 'Room A' }).filter({ hasText: '12:00' });
      await expect(marked).toBeVisible();

      // Ana sees the mark on her own screen (FE-31). / Ana ve la marca en su pantalla (FE-31).
      await page.goto('/mis-reservas');
      await expect(page.getByTestId('booking-row').filter({ hasText: '12:00' }).getByTestId('needs-relocation')).toBeVisible();

      await marked.getByRole('button', { name: 'Ver opciones de Room A' }).click();
      await op.getByRole('button', { name: 'Mover a Room B' }).click();
      await expect(op.getByTestId('notice')).toContainText('Reserva movida a Room B');
      await expect(op.getByTestId('marked-row').filter({ hasText: '12:00' })).toHaveCount(0);

      await page.goto('/mis-reservas');
      const row = page.getByTestId('booking-row').filter({ hasText: '12:00' });
      await expect(row).toContainText('Room B');
      await expect(row.getByTestId('needs-relocation')).toHaveCount(0);
      await row.getByRole('button', { name: 'Cancelar Room B' }).click();
      await page.getByRole('textbox', { name: 'Motivo' }).fill('Fin de la prueba');
      await page.getByRole('button', { name: 'Confirmar cancelación' }).click();
      await expect(page.getByTestId('notice')).toContainText('Reserva cancelada');

      // Leave the tenant as it was. / Dejar el tenant como estaba.
      await op.getByRole('button', { name: 'Terminar mantenimiento de Room A' }).click();
      await expect(op.getByTestId('notice')).toContainText('volvió a estar activo');
    } finally {
      await ctx.close();
    }
  });

  test('a member does not get the staff screens', async ({ page }) => {
    await page.goto('/mantenimiento');
    await expect(page.getByTestId('staff-only')).toBeVisible();
    await page.goto('/cuotas');
    await expect(page.getByTestId('staff-only')).toBeVisible();
    await expect(page.getByRole('link', { name: 'Mantenimiento' })).toHaveCount(0);
  });
});

test.describe('UC-215: monthly fees (staff)', () => {
  test('the operator reads the fees of a period', async ({ browser }) => {
    const ctx = await browser.newContext();
    const op = await ctx.newPage();
    try {
      await loginAs(op, 'olga', '/cuotas');
      await expect(op.getByRole('heading', { name: 'Cuotas mensuales' })).toBeVisible();
      await op.getByLabel('Período').fill('2020-01');
      await expect(op.getByTestId('no-fees')).toContainText('2020-01');
    } finally {
      await ctx.close();
    }
  });
});
