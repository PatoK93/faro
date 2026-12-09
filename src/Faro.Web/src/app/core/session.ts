import { Service } from '@angular/core';
import { environment } from '../../environments/environment';

/**
 * Who is using the app. Fixed from the environment until login arrives (step 10).
 * Quién usa la app. Fijo desde el entorno hasta que llegue el login (paso 10).
 */
@Service()
export class Session {
  readonly tenantId = environment.tenantId;
  readonly memberId = environment.memberId;
}
