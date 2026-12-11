import { HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiProblem } from './api-problem';
import { AuthService } from './auth.service';

/** Exactly the API origin: "http://localhost:5080.evil.test" must not match a plain prefix check. / Exactamente el origen de la API: "http://localhost:5080.evil.test" no debe pasar un chequeo de prefijo simple. */
const isApiCall = (url: string): boolean =>
  url === environment.apiBaseUrl || url.startsWith(`${environment.apiBaseUrl}/`);

const withToken = (req: HttpRequest<unknown>, token: string) =>
  req.clone({ setHeaders: { Authorization: `Bearer ${token}` } });

/**
 * Adds "Authorization: Bearer" to API calls only (never to other hosts), when there is a token (FE-12). If the API answers 401 the token is renewed once and the call
 * is repeated; if that fails too, the user goes back to login (FE-14).
 * Agrega "Authorization: Bearer" solo a llamadas a la API (nunca a otros hosts), si hay token (FE-12). Si la API responde 401 se renueva el token una vez y se repite
 * la llamada; si eso también falla, el usuario vuelve al ingreso (FE-14).
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.token();
  if (!token || !isApiCall(req.url)) {
    return next(req);
  }
  return next(withToken(req, token)).pipe(
    catchError((e: unknown) => {
      if (!(e instanceof ApiProblem) || e.status !== 401) {
        return throwError(() => e);
      }
      return from(auth.refresh()).pipe(
        switchMap(() => next(withToken(req, auth.token() ?? ''))),
        catchError(() => {
          auth.login(window.location.pathname + window.location.search);
          return throwError(() => e);
        }),
      );
    }),
  );
};
