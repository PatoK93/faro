// Proof for finding F-01 (docs/security/pentest-report.md): what an XSS could do without a CSP. It simulates the payload landing in the page (inline script added to the DOM)
// and reports whether the browser runs it. Only against your own local front. Run: `npx -y node@24 tools/security/csp-proof.mjs http://localhost:4200`
// Prueba del hallazgo F-01: qué haría un XSS sin CSP. Simula que el payload ya está en la página (script inline en el DOM) y dice si el navegador lo ejecuta. Solo contra tu front local.
import { createRequire } from 'node:module';
// Playwright lives in the front's node_modules. / Playwright está en node_modules del front.
const { chromium } = createRequire(new URL('../../src/Faro.Web/package.json', import.meta.url))('@playwright/test');

const url = process.argv[2] ?? 'http://localhost:4200';
if (!/^https?:\/\/(localhost|127\.0\.0\.1)(:\d+)?/.test(url)) { console.error('Refusing: only local targets / Solo destinos locales'); process.exit(2); }
const browser = await chromium.launch();
const page = await browser.newPage();
const violations = [];
page.on('console', (m) => m.text().includes('Content Security Policy') && violations.push(m.text().slice(0, 90)));
await page.goto(url);
const ran = await page.evaluate(() => {
  const s = document.createElement('script');
  s.textContent = 'window.__xss = "inline script ran, could read sessionStorage: " + Object.keys(sessionStorage).length + " keys"';
  document.body.appendChild(s);
  return window.__xss ?? 'blocked: the inline script did not run';
});
console.log(`${url}\n  ${ran}\n  CSP violations reported: ${violations.length}`);
await browser.close();
process.exit(String(ran).startsWith('blocked') ? 0 : 1);
