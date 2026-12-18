import { createContext, useContext, useMemo, useRef, type ReactNode } from 'react';
import type { FaroApiClient } from '../api/faro-api.generated';
import { createApiClient } from './api';
import { useAuth } from './auth';

export const ApiContext = createContext<FaroApiClient | null>(null);

export function useApi(): FaroApiClient {
  const api = useContext(ApiContext);
  if (!api) throw new Error('useApi needs <ApiProvider> / useApi necesita <ApiProvider>');
  return api;
}

/** One API client per session, wired to the token source (FE-12). / Un cliente de la API por sesión, conectado a la fuente del token (FE-12). */
export function ApiProvider({ children }: { children: ReactNode }) {
  const auth = useAuth();
  const authRef = useRef(auth);
  authRef.current = auth;
  const api = useMemo(
    () =>
      createApiClient({
        token: () => authRef.current.token,
        refresh: () => authRef.current.refresh(),
        login: (url) => authRef.current.login(url),
      }),
    [authRef],
  );
  return <ApiContext.Provider value={api}>{children}</ApiContext.Provider>;
}
