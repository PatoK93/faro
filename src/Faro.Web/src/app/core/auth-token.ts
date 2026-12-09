import { Service, signal } from '@angular/core';

/**
 * Holds the access token. Empty until OIDC login (step 10); the interceptor already reads it.
 * Guarda el token de acceso. Vacío hasta el login OIDC (paso 10); el interceptor ya lo lee.
 */
@Service()
export class AuthToken {
  readonly token = signal<string | null>(null);
}
