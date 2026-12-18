import { computed, inject, linkedSignal, Service } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { OAuthService } from 'angular-oauth2-oidc';
import { environment } from '../../environments/environment';

export const ROLE = { Member: 'Member', Operator: 'Operator', TenantAdmin: 'TenantAdmin' } as const;

/** The claims the API reads from the access token (BR-61). / Los claims que la API lee del token de acceso (BR-61). */
export interface FaroClaims {
  preferred_username?: string;
  tenant_id?: string;
  member_id?: string;
  roles?: string | string[];
}

/** Reads the payload of a JWT. It does not verify anything: only the API validates the token; the front just reads who it says you are. / Lee el payload de un JWT. No verifica nada: solo la API valida el token; el front solo lee quién dice que sos. */
export function decodeClaims(token: string | null, names = environment.oidc.claims): FaroClaims {
  if (!token) {
    return {};
  }
  try {
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const json = new TextDecoder().decode(Uint8Array.from(atob(payload), (c) => c.charCodeAt(0)));
    const claims = JSON.parse(json) as Record<string, unknown>;
    // Entra ID names the tenant and member claims differently: read them from the configured names (FE-17). / Entra ID nombra distinto los claims de tenant y miembro: se leen de los nombres configurados (FE-17).
    // Entra ID sends directory-extension claims as one-element arrays: take the first value. / Entra ID manda los claims de extensión como arreglos de un elemento: se toma el primer valor.
    const one = (v: unknown) => (Array.isArray(v) ? (v[0] as string | undefined) : (v as string | undefined));
    return {
      ...claims,
      tenant_id: one(claims[names.tenant]) ?? one(claims['tenant_id']),
      member_id: one(claims[names.member]) ?? one(claims['member_id']),
    } as FaroClaims;
  } catch {
    return {};
  }
}

/**
 * Login with OpenID Connect, authorization code + PKCE (UC-70). The token lives in sessionStorage (gone when the tab closes), is renewed before it expires, and
 * only the interceptor sends it, and only to the API (FE-12). The client is public: there is no secret in the front.
 * Login con OpenID Connect, authorization code + PKCE (UC-70). El token vive en sessionStorage (se borra al cerrar la pestaña), se renueva antes de vencer, y solo el
 * interceptor lo manda, y solo a la API (FE-12). El cliente es público: no hay secreto en el front.
 */
@Service()
export class AuthService {
  private readonly oauth = inject(OAuthService);
  private readonly router = inject(Router);
  // The library announces every change of its tokens as an event: events become a signal and the token is derived from it (linkedSignal), so there is no manual subscription to keep. A logout still sets it directly.
  // La librería anuncia cada cambio de tokens como evento: los eventos pasan a ser una señal y el token se deriva de ella (linkedSignal), sin suscripción manual. El cierre de sesión igual lo fija directo.
  private readonly authEvents = toSignal(this.oauth.events);
  private readonly accessToken = linkedSignal<unknown, string | null>({
    source: () => this.authEvents(),
    computation: () => this.read(),
  });

  readonly token = this.accessToken.asReadonly();
  readonly isLoggedIn = computed(() => this.accessToken() !== null);
  private readonly claims = computed(() => decodeClaims(this.accessToken()));
  readonly tenantId = computed(() => this.claims().tenant_id ?? null);
  readonly memberId = computed(() => this.claims().member_id ?? null);
  readonly userName = computed(() => this.claims().preferred_username ?? null);
  readonly roles = computed(() => [this.claims().roles ?? []].flat());
  /** Operator or TenantAdmin: acts for any member of the tenant (BR-60). / Operator o TenantAdmin: actúa por cualquier miembro del tenant (BR-60). */
  readonly isStaff = computed(
    () => this.roles().includes(ROLE.Operator) || this.roles().includes(ROLE.TenantAdmin),
  );

  /** Called once at startup: discovers the provider, finishes a login in progress and goes back to the screen that was asked for. / Se llama una vez al arrancar: descubre el proveedor, termina un login en curso y vuelve a la pantalla pedida. */
  async init(): Promise<void> {
    this.oauth.configure({
      issuer: environment.oidc.issuer,
      clientId: environment.oidc.clientId,
      redirectUri: `${window.location.origin}/`,
      postLogoutRedirectUri: `${window.location.origin}/`,
      responseType: 'code',
      scope: environment.oidc.scope,
      requireHttps: environment.oidc.requireHttps,
      showDebugInformation: false,
    });
    this.oauth.setStorage(sessionStorage);
    try {
      await this.oauth.loadDiscoveryDocumentAndTryLogin();
    } catch {
      this.accessToken.set(null); // provider down: the guard sends the user to log in, and the screen explains it / proveedor caído: el guard manda a ingresar y la pantalla lo explica
      return;
    }
    this.sync();
    this.oauth.setupAutomaticSilentRefresh();
    const back = this.oauth.state;
    if (this.isLoggedIn() && back) {
      await this.router.navigateByUrl(decodeURIComponent(back));
    }
  }

  login(returnUrl = '/'): void {
    this.oauth.initCodeFlow(returnUrl);
  }

  /** Ends the session here and at the provider. / Cierra la sesión acá y en el proveedor. */
  logout(): void {
    this.accessToken.set(null);
    this.oauth.logOut();
  }

  /** One renewal with the refresh token; throws if it cannot (FE-14). / Una renovación con el refresh token; falla si no puede (FE-14). */
  async refresh(): Promise<void> {
    await this.oauth.refreshToken();
    this.sync();
  }

  private read(): string | null {
    return this.oauth.hasValidAccessToken() ? this.oauth.getAccessToken() : null;
  }

  private sync(): void {
    this.accessToken.set(this.read());
  }
}
