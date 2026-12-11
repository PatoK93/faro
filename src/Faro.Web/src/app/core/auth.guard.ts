import { inject } from '@angular/core';
import { CanActivateFn } from '@angular/router';
import { AuthService } from './auth.service';

/** FE-11: no screen with data without a session; the user goes to the identity provider and comes back to the screen they asked for. / FE-11: ninguna pantalla con datos sin sesión; el usuario va al proveedor de identidad y vuelve a la pantalla pedida. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isLoggedIn()) {
    return true;
  }
  auth.login(state.url);
  return false;
};
