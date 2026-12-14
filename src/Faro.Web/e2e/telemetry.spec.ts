import { expect, test } from '@playwright/test';
import { loginAs } from './auth';

const otlp = 'http://localhost:4318';

/** Serves /config.json with browser telemetry on or off, then signs in and records what leaves the browser. / Sirve /config.json con telemetría encendida o apagada, ingresa y registra lo que sale del navegador. */
async function record(page: import('@playwright/test').Page, endpoint: string) {
  await page.route('**/config.json', (r) => r.fulfill({ json: { version: 'e2e', telemetry: { otlpEndpoint: endpoint } } }));
  const apiTrace: string[] = [];
  const foreign: string[] = [];
  let exports = 0;
  await page.route(`${otlp}/**`, (r) => {
    if (r.request().method() === 'POST') exports++;
    return r.fulfill({ status: 200, contentType: 'application/json', body: '{}', headers: { 'access-control-allow-origin': '*' } });
  });
  page.on('request', (req) => {
    const h = req.headers();
    if (req.url().startsWith('http://localhost:5080') && h['traceparent']) apiTrace.push(h['traceparent']);
    if (!req.url().startsWith('http://localhost:5080') && h['traceparent']) foreign.push(req.url());
  });
  await loginAs(page, 'ana');
  await page.waitForTimeout(6000); // the batch processor exports every ~5 s / el procesador por lotes exporta cada ~5 s
  return { apiTrace, foreign, exports: () => exports };
}

test.describe('FE-21, FE-22, NFR-55, NFR-56: browser telemetry', () => {
  test('on: API calls carry traceparent, no other host does, and spans are exported to the collector', async ({ page }) => {
    const r = await record(page, otlp);
    expect(r.apiTrace.length).toBeGreaterThan(0);
    expect(r.apiTrace[0]).toMatch(/^00-[0-9a-f]{32}-[0-9a-f]{16}-0[01]$/);
    expect(r.foreign).toEqual([]);
    expect(r.exports()).toBeGreaterThan(0);
    await expect(page.getByTestId('whoami')).toContainText('ana');
  });

  test('off (the default): no traceparent and nothing is sent to the collector', async ({ page }) => {
    const r = await record(page, '');
    expect(r.apiTrace).toEqual([]);
    expect(r.exports()).toBe(0);
    await expect(page.getByTestId('whoami')).toContainText('ana');
  });
});
