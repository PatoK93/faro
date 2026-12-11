import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { fakeAuth } from '../testing/test-providers';
import { authGuard } from './auth.guard';
import { AuthService } from './auth.service';

describe('authGuard (FE-11)', () => {
  const run = (auth: ReturnType<typeof fakeAuth>, url: string) => {
    TestBed.configureTestingModule({ providers: [{ provide: AuthService, useValue: auth }] });
    return TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
  };

  it('lets a signed-in user through', () => {
    const auth = fakeAuth();
    expect(run(auth, '/mis-reservas')).toBe(true);
    expect(auth.login).not.toHaveBeenCalled();
  });

  it('sends a signed-out user to the provider and remembers the screen they asked for', () => {
    const auth = fakeAuth({ token: null });
    expect(run(auth, '/mis-reservas?status=Pending')).toBe(false);
    expect(auth.login).toHaveBeenCalledWith('/mis-reservas?status=Pending');
  });
});
