import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../environments/environment';
import { ApiProblem } from './api-problem';
import { AuthToken } from './auth-token';
import { authInterceptor } from './auth.interceptor';
import { problemInterceptor } from './problem.interceptor';

describe('HTTP interceptors', () => {
  let http: HttpClient;
  let ctrl: HttpTestingController;
  let token: AuthToken;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    ctrl = TestBed.inject(HttpTestingController);
    token = TestBed.inject(AuthToken);
  });

  afterEach(() => ctrl.verify());

  it('sends no Authorization header while there is no token', () => {
    http.get(`${environment.apiBaseUrl}/x`).subscribe();
    const req = ctrl.expectOne(`${environment.apiBaseUrl}/x`);
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('adds the bearer token to API calls only', () => {
    token.token.set('abc');
    http.get(`${environment.apiBaseUrl}/x`).subscribe();
    http.get('https://other.example.test/y').subscribe();
    const api = ctrl.expectOne(`${environment.apiBaseUrl}/x`);
    const other = ctrl.expectOne('https://other.example.test/y');
    expect(api.request.headers.get('Authorization')).toBe('Bearer abc');
    expect(other.request.headers.has('Authorization')).toBe(false);
    api.flush({});
    other.flush({});
  });

  it('turns an HTTP error into an ApiProblem', () => {
    let caught: unknown;
    http.get(`${environment.apiBaseUrl}/x`).subscribe({ error: (e: unknown) => (caught = e) });
    ctrl
      .expectOne(`${environment.apiBaseUrl}/x`)
      .flush(
        { title: 'Conflict', code: 'SpaceNotAvailable' },
        { status: 409, statusText: 'Conflict' },
      );
    expect(caught).toBeInstanceOf(ApiProblem);
    expect((caught as ApiProblem).code).toBe('SpaceNotAvailable');
  });

  it('reads the Problem Details out of a Blob error body (the generated client asks for blobs)', async () => {
    const caught = new Promise<unknown>((resolve) =>
      http
        .get(`${environment.apiBaseUrl}/x`, { responseType: 'blob' })
        .subscribe({ error: resolve }),
    );
    const body = new Blob(
      [JSON.stringify({ title: 'Conflict', code: 'SpaceNotAvailable', rule: 'BR-06' })],
      { type: 'application/problem+json' },
    );
    ctrl
      .expectOne(`${environment.apiBaseUrl}/x`)
      .flush(body, { status: 409, statusText: 'Conflict' });
    const problem = (await caught) as ApiProblem;
    expect(problem).toBeInstanceOf(ApiProblem);
    expect(problem.code).toBe('SpaceNotAvailable');
    expect(problem.problem.rule).toBe('BR-06');
  });
});
