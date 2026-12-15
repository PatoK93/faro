import { expect } from '@playwright/test';
import { test } from './auth';

// FE-23, FE-24: the assistant answers from the tenant's own policies with sources, and says so when it has no evidence.
// The API runs with the deterministic provider (Ai__Provider=Fake in playwright.config.ts): no model, no cost.
// FE-23, FE-24: el asistente responde con las políticas del propio tenant y con fuentes, y lo dice cuando no tiene evidencia.
test.describe('Assistant', () => {
  test('answers with a source, and admits when it does not know', async ({ page }) => {
    await page.goto('/asistente');
    await page.getByRole('heading', { level: 1, name: 'Asistente' }).waitFor();

    await page
      .getByLabel('Tu pregunta')
      .fill('¿Cuánto me reembolsan si cancelo con más de 24 horas de anticipación?');
    await page.getByRole('button', { name: 'Preguntar' }).click();
    const first = page.getByTestId('turn').first();
    await expect(first.getByTestId('answer')).toContainText('100%');
    await expect(first.getByTestId('citation')).toContainText('politica-cancelacion');

    await page.getByLabel('Tu pregunta').fill('¿Cuál es la capital de Francia?');
    await page.getByRole('button', { name: 'Preguntar' }).click();
    const second = page.getByTestId('turn').nth(1);
    await expect(second.getByTestId('no-evidence')).toBeVisible();
    await expect(second.getByTestId('citation')).toHaveCount(0);
  });

  // Step 15B: the tool runs in faro-ai (Python) and reads the slots from the API with the user's own token, so this crosses the whole chain: browser, API, faro-ai, API again.
  // Paso 15B: la herramienta corre en faro-ai (Python) y lee las franjas de la API con el token del propio usuario: cruza toda la cadena.
  test('answers an availability question through the tool, with its citation', async ({ page }) => {
    await page.goto('/asistente');
    await page.getByLabel('Tu pregunta').fill('¿Qué salas hay disponibles el 2026-12-08?');
    await page.getByRole('button', { name: 'Preguntar' }).click();
    const turn = page.getByTestId('turn').first();
    await expect(turn.getByTestId('answer')).toContainText('franjas libres');
    await expect(turn.getByTestId('citation')).toContainText('tool:check_availability');
  });

  test('keeps the conversation out of web storage', async ({ page }) => {
    await page.goto('/asistente');
    await page.getByLabel('Tu pregunta').fill('una pregunta privada de prueba');
    await page.getByRole('button', { name: 'Preguntar' }).click();
    await expect(page.getByTestId('turn')).toHaveCount(1);
    const stored = await page.evaluate(
      () => JSON.stringify({ ...sessionStorage }) + JSON.stringify({ ...localStorage }),
    );
    expect(stored).not.toContain('una pregunta privada');
  });
});
