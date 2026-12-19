import { expect } from '@playwright/test';
import { test } from './auth';

/**
 * FE-34 end to end: Mis reservas asks for the first slice of 20 by cursor and offers Cargar más only when another slice exists. Walking many slices is proven with the API and unit tests.
 * FE-34 de punta a punta: Mis reservas pide la primera porción de 20 por cursor y ofrece Cargar más solo si hay otra porción. Recorrer muchas porciones se prueba con la API y las pruebas unitarias.
 */
test.describe('UC-218: bookings by cursor', () => {
  test('the first slice is requested with the cursor listing and a short list has no Cargar más', async ({ page }) => {
    const feed = page.waitForRequest((r) => r.url().includes('/bookings/feed') && r.url().includes('limit=20'));
    await page.goto('/mis-reservas');
    await feed;
    await expect(page.getByRole('heading', { name: 'Mis reservas' })).toBeVisible();
    await expect(page.getByTestId('load-more')).toHaveCount(0);
  });
});
