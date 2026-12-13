import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideOAuthClient } from 'angular-oauth2-oidc';
import { API_BASE_URL } from './api/faro-api.generated';
import { authInterceptor } from './core/auth.interceptor';
import { AuthService } from './core/auth.service';
import { problemInterceptor } from './core/problem.interceptor';
import { environment } from '../environments/environment';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    // withComponentInputBinding: query-string params arrive as component inputs. / los parámetros de la URL llegan como inputs.
    provideRouter(routes, withComponentInputBinding()),
    // Order: token first, then error normalization on the way back. / Orden: primero el token, después la normalización de errores a la vuelta.
    provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
    // Factory, not a value: /config.json is applied before bootstrap, after this module loads (FE-19). / Factoría y no valor: /config.json se aplica antes del arranque, después de cargar este módulo (FE-19).
    { provide: API_BASE_URL, useFactory: () => environment.apiBaseUrl },
    // OIDC (UC-70): the library only talks to the identity provider; our interceptor decides where the token goes. / OIDC (UC-70): la librería solo habla con el proveedor de identidad; nuestro interceptor decide a dónde va el token.
    provideOAuthClient(),
    provideAppInitializer(() => inject(AuthService).init()),
  ],
};
