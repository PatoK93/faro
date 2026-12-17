import { environment as azure } from './environment.azure';
import { environment as dev } from './environment.development';
import { environment as local } from './environment';
import { decodeClaims } from '../app/core/auth.service';
import staticWebApp from '../../public/staticwebapp.config.json';

const jwt = (payload: object) =>
  `e30.${btoa(JSON.stringify(payload)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')}.sig`;

describe('environments (FE-17)', () => {
  it('the Azure environment uses Entra ID over HTTPS, a public client and no secret of any kind', () => {
    expect(azure.oidc.issuer).toMatch(/^https:\/\/login\.microsoftonline\.com\/.+\/v2\.0$/);
    expect(azure.oidc.requireHttps).toBe(true);
    expect(azure.apiBaseUrl.startsWith('https://')).toBe(true);
    expect(JSON.stringify(azure).toLowerCase()).not.toMatch(/secret|password|key=/);
    expect(Object.keys(azure.oidc)).not.toContain('clientSecret');
  });

  it('the Azure static web app CSP names the exact API and identity origins, no wildcard (TD-47)', () => {
    const csp = (staticWebApp.globalHeaders as Record<string, string>)['Content-Security-Policy'];
    const connect = /connect-src ([^;]*)/.exec(csp)?.[1] ?? '';
    expect(connect).toContain('https://login.microsoftonline.com');
    expect(connect).not.toMatch(/\shttps:(\s|$)|\*/);
    expect(csp).toContain("script-src 'self'");
  });

  it('every environment has the same shape, so switching provider is only configuration', () => {
    expect(Object.keys(azure.oidc).sort()).toEqual(Object.keys(local.oidc).sort());
    expect(Object.keys(dev.oidc).sort()).toEqual(Object.keys(local.oidc).sort());
  });

  it('with Entra claim names, tenant and member are read from the extension claims', () => {
    const claims = decodeClaims(jwt({ extension_abc_tenantId: 't9', extension_abc_memberId: 'm9' }), {
      tenant: 'extension_abc_tenantId',
      member: 'extension_abc_memberId',
    });
    expect(claims).toMatchObject({ tenant_id: 't9', member_id: 'm9' });
  });

  it('reads the shape Entra ID really sends: extn.* claims as one-element arrays', () => {
    const claims = decodeClaims(jwt({ 'extn.tenantId': ['t7'], 'extn.memberId': ['m7'], roles: ['TenantAdmin'] }), azure.oidc.claims);
    expect(claims).toMatchObject({ tenant_id: 't7', member_id: 'm7' });
  });

  it('with the default names, Keycloak tokens read exactly as before', () => {
    expect(decodeClaims(jwt({ tenant_id: 't1', member_id: 'm1' }), local.oidc.claims)).toMatchObject({
      tenant_id: 't1',
      member_id: 'm1',
    });
  });
});

describe('Static Web Apps config (FE-18)', () => {
  it('falls back to index.html for front routes without swallowing real files', () => {
    expect(staticWebApp.navigationFallback.rewrite).toBe('/index.html');
    expect(staticWebApp.navigationFallback.exclude).toContain('/*.{js,css,ico,png,jpg,svg,woff,woff2,json,txt,map}');
  });

  it('sets the security headers of FE-15, never caches index.html and caches hashed files for a year', () => {
    expect(staticWebApp.globalHeaders).toMatchObject({
      'X-Content-Type-Options': 'nosniff',
      'X-Frame-Options': 'DENY',
      'Referrer-Policy': 'no-referrer',
    });
    const header = (route: string) => staticWebApp.routes.find((r) => r.route === route)?.headers['Cache-Control'];
    expect(header('/index.html')).toBe('no-store');
    expect(header('/*.js')).toContain('max-age=31536000');
    expect(header('/*.css')).toContain('immutable');
  });
});
