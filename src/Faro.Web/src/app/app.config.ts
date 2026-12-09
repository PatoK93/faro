import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { API_BASE_URL } from './api/faro-api.generated';
import { authInterceptor } from './core/auth.interceptor';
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
    { provide: API_BASE_URL, useValue: environment.apiBaseUrl },
  ],
};
