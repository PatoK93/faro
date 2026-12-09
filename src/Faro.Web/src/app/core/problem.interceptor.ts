import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, from, map, Observable, of, switchMap, throwError } from 'rxjs';
import { toApiProblem } from './api-problem';

/**
 * Turns every failed HTTP call into an ApiProblem before it reaches the screens.
 * The generated client asks for blobs, so an error body arrives as a Blob and must be read first.
 * Convierte cada llamada HTTP fallida en un ApiProblem antes de llegar a las pantallas.
 * El cliente generado pide blobs, así que el cuerpo del error llega como Blob y hay que leerlo primero.
 */
export const problemInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(
    catchError((e: unknown) =>
      e instanceof HttpErrorResponse
        ? errorBody(e).pipe(switchMap((body) => throwError(() => toApiProblem(e, body))))
        : throwError(() => e),
    ),
  );

function errorBody(e: HttpErrorResponse): Observable<unknown> {
  if (!(e.error instanceof Blob)) {
    return of(e.error);
  }
  return from(e.error.text()).pipe(
    map((text): unknown => {
      try {
        return JSON.parse(text);
      } catch {
        return text;
      }
    }),
    catchError(() => of(undefined)),
  );
}
