import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { OAuthService } from 'angular-oauth2-oidc';
import { Subject } from 'rxjs';
import { AuthService, decodeClaims } from './auth.service';

/** A JWT-shaped string with the given payload. The front never verifies the signature (the API does). / Un string con forma de JWT y el payload dado. El front nunca verifica la firma (la API sí). */
const jwt = (payload: object) =>
  `e30.${btoa(JSON.stringify(payload)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '')}.sig`;

describe('decodeClaims', () => {
  it('reads tenant, member, roles and name from the payload', () => {
    const c = decodeClaims(
      jwt({ tenant_id: 't1', member_id: 'm1', roles: ['Member'], preferred_username: 'ana' }),
    );
    expect(c).toMatchObject({ tenant_id: 't1', member_id: 'm1', preferred_username: 'ana' });
  });

  it('returns nothing for no token or garbage, never throws', () => {
    expect(decodeClaims(null)).toEqual({});
    expect(decodeClaims('not-a-jwt')).toEqual({});
    expect(decodeClaims('a.b.c')).toEqual({});
  });
});

describe('AuthService (UC-70)', () => {
  const oauth = {
    configure: vi.fn(),
    setStorage: vi.fn(),
    loadDiscoveryDocumentAndTryLogin: vi.fn(() => Promise.resolve(true)),
    setupAutomaticSilentRefresh: vi.fn(),
    events: new Subject<unknown>(),
    hasValidAccessToken: vi.fn(() => false),
    getAccessToken: vi.fn(() => ''),
    state: '',
    initCodeFlow: vi.fn(),
    logOut: vi.fn(),
    refreshToken: vi.fn(() => Promise.resolve()),
  };

  const create = () => {
    TestBed.configureTestingModule({
      providers: [
        { provide: OAuthService, useValue: oauth },
        { provide: Router, useValue: { navigateByUrl: vi.fn() } },
      ],
    });
    return TestBed.inject(AuthService);
  };

  beforeEach(() => {
    vi.clearAllMocks();
    oauth.hasValidAccessToken.mockReturnValue(false);
    oauth.state = '';
  });

  it('uses authorization code with PKCE, keeps the token in sessionStorage and holds no secret', async () => {
    const auth = create();
    await auth.init();
    const config = oauth.configure.mock.calls[0][0];
    expect(config.responseType).toBe('code');
    expect(config.clientId).toBe('faro-web');
    expect(config).not.toHaveProperty('dummyClientSecret');
    expect(config).not.toHaveProperty('clientSecret');
    expect(oauth.setStorage).toHaveBeenCalledWith(sessionStorage);
  });

  it('is signed out until the provider gives a valid token', async () => {
    const auth = create();
    await auth.init();
    expect(auth.isLoggedIn()).toBe(false);
    expect(auth.tenantId()).toBeNull();
  });

  it('exposes tenant, member and roles of the token, and tells staff from members', async () => {
    oauth.hasValidAccessToken.mockReturnValue(true);
    oauth.getAccessToken.mockReturnValue(
      jwt({ tenant_id: 't1', roles: ['Operator'], preferred_username: 'olga' }),
    );
    const auth = create();
    await auth.init();
    expect(auth.isLoggedIn()).toBe(true);
    expect(auth.tenantId()).toBe('t1');
    expect(auth.memberId()).toBeNull();
    expect(auth.isStaff()).toBe(true);
    expect(auth.userName()).toBe('olga');
  });

  it('a Member is not staff, and a single role claim as a string also works', async () => {
    oauth.hasValidAccessToken.mockReturnValue(true);
    oauth.getAccessToken.mockReturnValue(
      jwt({ tenant_id: 't1', member_id: 'm1', roles: 'Member' }),
    );
    const auth = create();
    await auth.init();
    expect(auth.isStaff()).toBe(false);
    expect(auth.roles()).toEqual(['Member']);
    expect(auth.memberId()).toBe('m1');
  });

  it('logout clears the token and ends the session at the provider', async () => {
    oauth.hasValidAccessToken.mockReturnValue(true);
    oauth.getAccessToken.mockReturnValue(jwt({ tenant_id: 't1', roles: ['Member'] }));
    const auth = create();
    await auth.init();
    auth.logout();
    expect(auth.isLoggedIn()).toBe(false);
    expect(oauth.logOut).toHaveBeenCalledTimes(1);
  });

  it('a token the library renews on its own shows up without any manual subscription', async () => {
    const auth = create();
    await auth.init();
    expect(auth.isLoggedIn()).toBe(false);
    oauth.hasValidAccessToken.mockReturnValue(true);
    oauth.getAccessToken.mockReturnValue(jwt({ tenant_id: 't1', roles: ['Member'] }));
    oauth.events.next({ type: 'token_received' });
    expect(auth.isLoggedIn()).toBe(true);
    expect(auth.tenantId()).toBe('t1');
  });

  it('a provider that is down leaves the app signed out instead of crashing the start', async () => {
    oauth.loadDiscoveryDocumentAndTryLogin.mockRejectedValueOnce(new Error('network'));
    const auth = create();
    await expect(auth.init()).resolves.toBeUndefined();
    expect(auth.isLoggedIn()).toBe(false);
  });
});
