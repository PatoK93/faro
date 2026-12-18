import { FaroApiClient } from '../api/faro-api.generated';
import { environment } from './env';
import { toApiProblem } from './problem';

/** What the API client needs from the session. / Lo que el cliente de la API necesita de la sesión. */
export interface TokenSource {
  token(): string | null;
  /** One renewal with the refresh token; throws if it cannot (FE-14). / Una renovación con el refresh token; falla si no puede (FE-14). */
  refresh(): Promise<void>;
  /** Back to the identity provider. / De vuelta al proveedor de identidad. */
  login(returnUrl: string): void;
}

/** Exactly the API origin: "http://localhost:5080.evil.test" must not match a plain prefix check. / Exactamente el origen de la API: "http://localhost:5080.evil.test" no debe pasar un chequeo de prefijo. */
export const isApiCall = (url: string, base = environment.apiBaseUrl): boolean =>
  url === base || url.startsWith(`${base}/`);

/**
 * The transport under the generated client. It adds "Authorization: Bearer" to API calls only (FE-12), renews the token once on a 401 and repeats the call
 * (FE-14), and turns every failure into an ApiProblem so the generated client never sees an error status (FE-28).
 * El transporte bajo el cliente generado. Agrega el Bearer solo a llamadas a la API (FE-12), renueva el token una vez ante un 401 y repite la llamada (FE-14),
 * y convierte toda falla en un ApiProblem: el cliente generado nunca ve un estado de error (FE-28).
 */
export function createTransport(tokens: TokenSource, fetchFn: typeof fetch = (...a) => fetch(...a)) {
  const send = async (url: RequestInfo, init: RequestInit | undefined, token: string | null) => {
    const headers = new Headers(init?.headers);
    if (token && isApiCall(String(url))) headers.set('Authorization', `Bearer ${token}`);
    return fetchFn(url, { ...init, headers });
  };

  return {
    async fetch(url: RequestInfo, init?: RequestInit): Promise<Response> {
      let res: Response;
      try {
        res = await send(url, init, tokens.token());
        if (res.status === 401 && tokens.token() && isApiCall(String(url))) {
          try {
            await tokens.refresh();
            res = await send(url, init, tokens.token());
          } catch {
            tokens.login(window.location.pathname + window.location.search);
          }
        }
      } catch {
        throw toApiProblem(0);
      }
      if (res.ok) return res;
      const text = await res.text().catch(() => '');
      let body: unknown = text;
      try {
        body = text ? JSON.parse(text) : undefined;
      } catch {
        /* not JSON / no es JSON */
      }
      throw toApiProblem(res.status, body);
    },
  };
}

export function createApiClient(tokens: TokenSource, base = environment.apiBaseUrl): FaroApiClient {
  return new FaroApiClient(base, createTransport(tokens));
}
