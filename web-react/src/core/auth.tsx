import { UserManager, WebStorageStateStore, type User } from 'oidc-client-ts';
import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { decodeClaims, isStaffRole } from './claims';
import { environment } from './env';

/** What screens read about the session (FE-13): ids come from the token claims, never from the environment. / Lo que las pantallas leen de la sesión (FE-13): los ids salen de los claims del token. */
export interface AuthState {
  ready: boolean;
  token: string | null;
  isLoggedIn: boolean;
  userName: string | null;
  tenantId: string | null;
  memberId: string | null;
  roles: string[];
  isStaff: boolean;
  /** True when the redirect to the identity provider failed after retrying (provider down or unreachable). / Verdadero si la redirección al proveedor de identidad falló tras reintentar. */
  loginFailed: boolean;
  login(returnUrl?: string): void;
  logout(): void;
  refresh(): Promise<void>;
}

export const AuthContext = createContext<AuthState | null>(null);

export function useAuth(): AuthState {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth needs <AuthProvider> / useAuth necesita <AuthProvider>');
  return ctx;
}

/** Builds the facts screens read out of a token. Pure, so it is tested without a browser. / Arma lo que las pantallas leen de un token. Pura: se prueba sin navegador. */
export function stateFromToken(token: string | null) {
  const claims = decodeClaims(token);
  const roles = [claims.roles ?? []].flat();
  return {
    token,
    isLoggedIn: token !== null,
    userName: claims.preferred_username ?? null,
    tenantId: claims.tenant_id ?? null,
    memberId: claims.member_id ?? null,
    roles,
    isStaff: isStaffRole(roles),
  };
}

function makeManager(): UserManager {
  return new UserManager({
    authority: environment.oidc.issuer,
    client_id: environment.oidc.clientId,
    redirect_uri: `${window.location.origin}/`,
    post_logout_redirect_uri: `${window.location.origin}/`,
    response_type: 'code',
    scope: environment.oidc.scope,
    // Tab-scoped storage: the token is gone when the tab closes and never reaches localStorage (FE-30). / Almacenamiento de la pestaña: el token se borra al cerrarla y nunca llega a localStorage (FE-30).
    userStore: new WebStorageStateStore({ store: window.sessionStorage }),
    stateStore: new WebStorageStateStore({ store: window.sessionStorage }),
    automaticSilentRenew: true,
  });
}

/**
 * Login with OpenID Connect, authorization code + PKCE (UC-184), same client and realm as the Angular front. The token lives only in memory and in sessionStorage,
 * is renewed before it expires, and only the API transport sends it (FE-12).
 * Login con OpenID Connect, authorization code + PKCE (UC-184), mismo cliente y realm que el front Angular. El token vive solo en memoria y en sessionStorage,
 * se renueva antes de vencer y solo el transporte de la API lo manda (FE-12).
 */
export function AuthProvider({ children, manager }: { children: ReactNode; manager?: UserManager }) {
  const mgr = useRef<UserManager | null>(manager ?? null);
  const [token, setToken] = useState<string | null>(null);
  const [ready, setReady] = useState(false);
  const tokenRef = useRef<string | null>(null);
  const [loginFailed, setLoginFailed] = useState(false);

  const apply = useCallback((user: User | null | undefined) => {
    const t = user && !user.expired ? user.access_token : null;
    tokenRef.current = t;
    setToken(t);
  }, []);

  // The startup runs once even if React mounts the effect twice (StrictMode): the code in the address bar can be exchanged only once. / El arranque corre una vez aunque React monte el efecto dos veces (StrictMode): el código de la barra solo se puede canjear una vez.
  const starting = useRef<Promise<void> | null>(null);

  useEffect(() => {
    mgr.current ??= makeManager();
    const m = mgr.current;
    const onLoaded = (u: User) => apply(u);
    const onGone = () => apply(null);
    m.events.addUserLoaded(onLoaded);
    m.events.addUserUnloaded(onGone);
    m.events.addAccessTokenExpired(onGone);
    starting.current ??= (async () => {
      try {
        const params = new URLSearchParams(window.location.search);
        if (params.has('code') && params.has('state')) {
          const user = await m.signinCallback();
          // Back to the screen that was asked for, without the code in the address bar. / De vuelta a la pantalla pedida, sin el código en la barra de direcciones.
          window.history.replaceState({}, '', typeof user?.state === 'string' ? user.state : '/');
          apply(user);
        } else {
          apply(await m.getUser());
        }
      } catch {
        apply(null); // provider down: the guard sends the user to log in, and the screen explains it / proveedor caído
      }
    })();
    void starting.current.then(() => setReady(true));
    return () => {
      m.events.removeUserLoaded(onLoaded);
      m.events.removeUserUnloaded(onGone);
      m.events.removeAccessTokenExpired(onGone);
    };
  }, [apply]);

  const value = useMemo<AuthState>(
    () => ({
      ready,
      ...stateFromToken(token),
      loginFailed,
      // The redirect needs the provider's discovery document: one failed request must not leave the user on a dead screen, so it is tried three times. / La redirección necesita el documento de descubrimiento del proveedor: un pedido fallido no puede dejar al usuario en una pantalla muerta, así que se intenta tres veces.
      login: (returnUrl = '/') => {
        setLoginFailed(false);
        void (async () => {
          for (let attempt = 1; attempt <= 3; attempt++) {
            try {
              await mgr.current?.signinRedirect({ state: returnUrl });
              return;
            } catch {
              await new Promise((r) => setTimeout(r, 500 * attempt));
            }
          }
          setLoginFailed(true);
        })();
      },
      logout: () => {
        apply(null);
        void mgr.current?.signoutRedirect();
      },
      refresh: async () => {
        const user = await mgr.current?.signinSilent();
        apply(user);
        if (!user) throw new Error('refresh failed');
      },
    }),
    [ready, token, apply, loginFailed],
  );
  // Nothing renders until the start-up ends: the router must read the address AFTER the code was exchanged and the address was set back to the screen asked for (UC-184).
  // No se dibuja nada hasta terminar el arranque: el router tiene que leer la dirección DESPUÉS de canjear el código y de volver a la pantalla pedida (UC-184).
  return (
    <AuthContext.Provider value={value}>
      {ready ? children : <p role="status">Iniciando sesión…</p>}
    </AuthContext.Provider>
  );
}
