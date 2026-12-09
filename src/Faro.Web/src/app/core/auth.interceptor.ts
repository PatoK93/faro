import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { environment } from '../../environments/environment';
import { AuthToken } from './auth-token';

/**
 * Adds "Authorization: Bearer" to API calls only (never to other hosts), when there is a token.
 * Agrega "Authorization: Bearer" solo a llamadas a la API (nunca a otros hosts), si hay token.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const token = inject(AuthToken).token();
  if (!token || !req.url.startsWith(environment.apiBaseUrl)) {
    return next(req);
  }
  return next(req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }));
};
