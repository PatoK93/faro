import { inject, Service } from '@angular/core';
import { AuthService } from './auth.service';

/**
 * Who is using the app, read from the token claims (FE-13): the environment no longer carries ids.
 * Quién usa la app, leído de los claims del token (FE-13): el entorno ya no lleva ids.
 */
@Service()
export class Session {
  private readonly auth = inject(AuthService);

  /** The tenant of the token; empty only when the account has none, and then every call answers 403 and the header says so. / El tenant del token; vacío solo si la cuenta no tiene, y entonces cada llamada responde 403 y la barra lo avisa. */
  get tenantId(): string {
    return this.auth.tenantId() ?? '';
  }

  /** The member of the token; absent for staff accounts. / El miembro del token; ausente en cuentas del personal. */
  get memberId(): string | undefined {
    return this.auth.memberId() ?? undefined;
  }

  get isStaff(): boolean {
    return this.auth.isStaff();
  }
}
