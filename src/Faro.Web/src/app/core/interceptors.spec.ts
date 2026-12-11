import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../environments/environment';
import { fakeAuth } from '../testing/test-providers';
import { ApiProblem } from './api-problem';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { problemInterceptor } from './problem.interceptor';

describe('HTTP interceptors', () => {
  let http: HttpClient;
  let ctrl: HttpTestingController;
  let auth: ReturnType<typeof fakeAuth>;

  const setup = (a: ReturnType<typeof fakeAuth>) => {
    auth = a;
    TestBed.configureTestingModule({
      providers: [
        { provide: AuthService, useValue: a },
        provideHttpClient(withInterceptors([authInterceptor, problemInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    ctrl = TestBed.inject(HttpTestingController);
  };

  afterEach(() => ctrl.verify());

  it('sends no Authorization header while there is no token', () => {
    setup(fakeAuth({ token: null }));
    http.get(`${environment.apiBaseUrl}/x`).subscribe();
    const req = ctrl.expectOne(`${environment.apiBaseUrl}/x`);
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('FE-12: adds the bearer token to API calls only', () => {
    setup(fakeAuth({ token: 'abc' }));
    http.get(`${environment.apiBaseUrl}/x`).subscribe();
    http.get('https://other.example.test/y').subscribe();
    const api = ctrl.expectOne(`${environment.apiBaseUrl}/x`);
    const other = ctrl.expectOne('https://other.example.test/y');
    expect(api.request.headers.get('Authorization')).toBe('Bearer abc');
    expect(other.request.headers.has('Authorization')).toBe(false);
    api.flush({});
    other.flush({});
  });

  it('FE-12: a look-alike host that merely starts with the API address gets no token', () => {
    setup(fakeAuth({ token: 'abc' }));
    const lookAlike = `${environment.apiBaseUrl}.evil.example.test/steal`;
    http.get(lookAlike).subscribe();
    const req = ctrl.expectOne(lookAlike);
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('turns an HTTP error into an ApiProblem', () => {
    setup(fakeAuth());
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
    setup(fakeAuth());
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

  describe('FE-14: 401 and 403', () => {
    it('renews the token once on a 401 and repeats the call with the new token', async () => {
      setup(fakeAuth({ token: 'old' }));
      auth.refresh.mockImplementation(() => {
        auth.token.set('new');
        return Promise.resolve();
      });
      const result = new Promise<unknown>((resolve) =>
        http.get(`${environment.apiBaseUrl}/x`).subscribe(resolve),
      );
      const first = ctrl.expectOne(`${environment.apiBaseUrl}/x`);
      expect(first.request.headers.get('Authorization')).toBe('Bearer old');
      first.flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
      await vi.waitFor(() => expect(auth.refresh).toHaveBeenCalledTimes(1));
      const retry = await vi.waitFor(() => ctrl.expectOne(`${environment.apiBaseUrl}/x`));
      expect(retry.request.headers.get('Authorization')).toBe('Bearer new');
      retry.flush({ ok: true });
      expect(await result).toEqual({ ok: true });
      expect(auth.login).not.toHaveBeenCalled();
    });

    it('goes back to login when the renewal fails, and the caller still gets the 401', async () => {
      setup(fakeAuth({ token: 'old' }));
      auth.refresh.mockRejectedValue(new Error('refresh token expired'));
      const caught = new Promise<unknown>((resolve) =>
        http.get(`${environment.apiBaseUrl}/x`).subscribe({ error: resolve }),
      );
      ctrl
        .expectOne(`${environment.apiBaseUrl}/x`)
        .flush({ title: 'Unauthorized' }, { status: 401, statusText: 'Unauthorized' });
      const problem = (await caught) as ApiProblem;
      expect(problem.status).toBe(401);
      expect(auth.login).toHaveBeenCalledTimes(1);
    });

    it('explains a permission 403 in plain language, but keeps the explanation of a business 403', async () => {
      setup(fakeAuth());
      const permission = new Promise<unknown>((resolve) =>
        http.get(`${environment.apiBaseUrl}/a`).subscribe({ error: resolve }),
      );
      ctrl
        .expectOne(`${environment.apiBaseUrl}/a`)
        .flush(
          { title: 'Forbidden', detail: 'You do not have permission to do this.' },
          { status: 403, statusText: 'Forbidden' },
        );
      const p = (await permission) as ApiProblem;
      expect(p.problem.title).toBe('No tenés permiso para esto');

      const business = new Promise<unknown>((resolve) =>
        http.get(`${environment.apiBaseUrl}/b`).subscribe({ error: resolve }),
      );
      ctrl
        .expectOne(`${environment.apiBaseUrl}/b`)
        .flush(
          { title: 'A business rule was violated', code: 'MemberBlocked', detail: 'Bloqueado' },
          { status: 403, statusText: 'Forbidden' },
        );
      const b = (await business) as ApiProblem;
      expect(b.code).toBe('MemberBlocked');
      expect(b.problem.detail).toBe('Bloqueado');
    });
  });
});
