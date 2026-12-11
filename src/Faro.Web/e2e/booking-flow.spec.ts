import { expect, Page } from '@playwright/test';
import { loginAs, test } from './auth';

/** Goes to availability for a 60-minute meeting room and picks the slot at `hour` (Buenos Aires time). / Va a disponibilidad de una sala de 60 minutos y elige la franja de `hour`. */
async function pickSlot(page: Page, room: string, hour: string) {
  await page.goto('/disponibilidad');
  const card = page.getByRole('region', { name: `Franjas de ${room}` });
  await expect(card).toBeVisible();
  await card.getByRole('link', { name: new RegExp(`^${hour}:00 a .*reservar ${room}$`) }).click();
  await expect(page).toHaveURL(/\/reservar\?/);
}

test.describe('UC-20: spaces', () => {
  test('lists the seeded spaces and filters by type and capacity', async ({ page }) => {
    await page.goto('/espacios');
    await expect(page.getByTestId('space-card')).toHaveCount(4);

    await page.getByLabel('Tipo').selectOption('MeetingRoom');
    await expect(page.getByTestId('space-card')).toHaveCount(2);

    await page.getByLabel('Capacidad mínima').fill('8');
    await expect(page.getByTestId('space-card')).toHaveCount(1);
    await expect(page.getByRole('heading', { name: 'Room B' })).toBeVisible();
  });

  test('goes from a space to its availability', async ({ page }) => {
    await page.goto('/espacios');
    await page.getByRole('link', { name: 'Ver disponibilidad de Booth 1' }).click();
    await expect(page).toHaveURL(/\/disponibilidad\?spaceId=/);
    await expect(page.getByRole('region', { name: 'Franjas de Booth 1' })).toBeVisible();
    await expect(page.getByRole('region', { name: 'Franjas de Room A' })).toHaveCount(0);
  });
});

test.describe('UC-21: availability', () => {
  test('shows slots in the location time zone and validates the duration', async ({ page }) => {
    await page.goto('/disponibilidad');
    const room = page.getByRole('region', { name: 'Franjas de Room A' });
    await expect(
      room.getByRole('link', { name: /^08:00 a 09:00, reservar Room A$/ }),
    ).toBeVisible();

    await page.getByLabel('Duración (minutos)').fill('10');
    await expect(page.getByText('La duración mínima es de 30 minutos')).toBeVisible();
  });
});

test.describe('UC-22 and UC-23: book, confirm and cancel', () => {
  test('full flow: availability → reserve → price → confirm → my bookings → cancel with refund notice', async ({
    page,
  }) => {
    await pickSlot(page, 'Room A', '10');

    await expect(page.getByRole('heading', { name: 'Nueva reserva' })).toBeVisible();
    await page.getByRole('button', { name: 'Reservar' }).click();

    // The click above: component → NSwag client → interceptors → API → back to the screen.
    // El clic de arriba: componente → cliente NSwag → interceptores → API → de vuelta a la pantalla.
    const price = page.getByRole('region', { name: 'Precio de la reserva' });
    await expect(price.getByRole('heading', { name: 'Reserva pendiente' })).toBeVisible();
    await expect(price.getByTestId('total')).toContainText('$');
    await expect(price.getByRole('row', { name: /IVA/ })).toBeVisible();

    await price.getByRole('button', { name: 'Confirmar reserva' }).click();
    // The payment runs in Billing through the broker: the screen waits and shows the invoice when it is done.
    // El pago corre en Facturación a través del broker: la pantalla espera y muestra la factura cuando termina.
    await expect(price.getByRole('heading', { name: 'Reserva confirmada' })).toBeVisible({
      timeout: 30_000,
    });
    await expect(price.getByTestId('invoice')).toContainText('Factura A-');

    await price.getByRole('link', { name: 'Ir a Mis reservas' }).click();
    const row = page
      .getByTestId('booking-row')
      .filter({ hasText: 'Room A' })
      .filter({ hasText: '10:00' });
    await expect(row.getByText('Confirmada')).toBeVisible();

    await row.getByRole('button', { name: 'Cancelar Room A' }).click();
    const panel = page.getByTestId('cancel-panel');
    await expect(panel.getByTestId('refund-notice')).toContainText('te reembolsamos');

    // A reason is required. / El motivo es obligatorio.
    await panel.getByRole('button', { name: 'Confirmar cancelación' }).click();
    await expect(panel.getByText('Contanos el motivo de la cancelación')).toBeVisible();

    await panel.getByRole('textbox', { name: 'Motivo' }).fill('Cambio de planes');
    await panel.getByRole('button', { name: 'Confirmar cancelación' }).click();
    await expect(page.getByTestId('notice')).toContainText('Reserva cancelada');
    await expect(
      page.getByTestId('booking-row').filter({ hasText: '10:00' }).getByText('Cancelada'),
    ).toBeVisible();
  });

  test('shows the API business error (Problem Details) when the slot is taken', async ({
    page,
    browser,
  }) => {
    // Open the same slot in two screens before either reserves: the second one must be refused.
    // Abrir la misma franja en dos pantallas antes de reservar: la segunda tiene que ser rechazada.
    await pickSlot(page, 'Room B', '14');
    const url = page.url();
    const other = await (await browser.newContext()).newPage();
    await loginAs(other, 'ana', url);

    await page.getByRole('button', { name: 'Reservar' }).click();
    await expect(page.getByRole('heading', { name: 'Reserva pendiente' })).toBeVisible();

    await other.getByRole('button', { name: 'Reservar' }).click();
    const alert = other.getByTestId('problem-alert');
    await expect(alert).toBeVisible();
    await expect(alert).toContainText(/SpaceNotAvailable|MemberHasOverlappingBooking/);
    await expect(alert).toContainText('BR-0');
    await other.context().close();
  });

  test('filters my bookings by status', async ({ page }) => {
    await page.goto('/mis-reservas');
    await expect(page.getByTestId('booking-row').first()).toBeVisible();
    await page.getByLabel('Estado').selectOption('Cancelled');
    const rows = page.getByTestId('booking-row');
    await expect(rows.first()).toBeVisible();
    for (const text of await rows.locator('.badge').allTextContents()) {
      expect(text).toBe('Cancelada');
    }
  });
});

test.describe('API down', () => {
  test('explains the connection problem instead of a blank screen', async ({ page }) => {
    await page.route('**/api/v1/**', (route) => route.abort('failed'));
    await page.goto('/espacios');
    await expect(page.getByTestId('problem-alert')).toContainText('Sin conexión con la API');
  });
});

test.describe('FE-02: time zone', () => {
  test('shows the hours of the location even when the browser is in another time zone', async ({
    browser,
  }) => {
    const context = await browser.newContext({ timezoneId: 'Asia/Tokyo', locale: 'en-US' });
    const page = await context.newPage();
    await loginAs(page, 'ana', '/disponibilidad');
    // Opening hours are 08:00 to 20:00 in Buenos Aires: the first slot is still 08:00 for a browser in Tokyo.
    await expect(
      page.getByRole('region', { name: 'Franjas de Room A' }).getByRole('link').first(),
    ).toHaveText('08:00 a 09:00');
    await context.close();
  });
});
