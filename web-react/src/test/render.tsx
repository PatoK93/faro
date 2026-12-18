import { render } from '@testing-library/react';
import type { ReactElement } from 'react';
import { MemoryRouter } from 'react-router';
import type { FaroApiClient } from '../api/faro-api.generated';
import { ApiContext } from '../core/api-context';
import { AuthContext, stateFromToken, type AuthState } from '../core/auth';
import { CatalogContext, type CatalogState } from '../core/catalog';

/** A JWT with the claims screens read; unsigned, as only the API validates tokens. / Un JWT con los claims que leen las pantallas; sin firma, porque solo la API valida. */
export function fakeToken(claims: Record<string, unknown>): string {
  const b64 = (o: unknown) => btoa(JSON.stringify(o)).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${b64({ alg: 'none' })}.${b64(claims)}.x`;
}

export const MEMBER = fakeToken({ preferred_username: 'ana', tenant_id: 'T1', member_id: 'M1', roles: ['Member'] });
export const STAFF = fakeToken({ preferred_username: 'olga', tenant_id: 'T1', roles: ['Operator'] });

export function fakeAuth(token: string | null = MEMBER, over: Partial<AuthState> = {}): AuthState {
  return {
    ready: true,
    ...stateFromToken(token),
    login: () => undefined,
    logout: () => undefined,
    refresh: async () => undefined,
    loginFailed: false,
    ...over,
  };
}

export const fakeCatalog: CatalogState = {
  loading: false,
  error: undefined,
  currency: 'Ars',
  spaceName: (id) => (id === 'S1' ? 'Room A' : 'Espacio'),
  timeZone: () => 'America/Argentina/Buenos_Aires',
  locationName: () => 'Sede',
};

/** Renders a screen with a fake API client, a fake session and a fake catalog, at `route`. / Dibuja una pantalla con cliente de API, sesión y catálogo falsos, en `route`. */
export function renderScreen(
  ui: ReactElement,
  opts: { api?: Partial<Record<keyof FaroApiClient, unknown>>; token?: string | null; route?: string; auth?: Partial<AuthState> } = {},
) {
  const api = (opts.api ?? {}) as unknown as FaroApiClient;
  return render(
    <AuthContext.Provider value={fakeAuth(opts.token === undefined ? MEMBER : opts.token, opts.auth)}>
      <ApiContext.Provider value={api}>
        <CatalogContext.Provider value={fakeCatalog}>
          <MemoryRouter initialEntries={[opts.route ?? '/']}>{ui}</MemoryRouter>
        </CatalogContext.Provider>
      </ApiContext.Provider>
    </AuthContext.Provider>,
  );
}
