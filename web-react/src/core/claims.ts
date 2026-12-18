import { environment } from './env';

export const ROLE = { Member: 'Member', Operator: 'Operator', TenantAdmin: 'TenantAdmin' } as const;

/** The claims the API reads from the access token (BR-61). / Los claims que la API lee del token de acceso (BR-61). */
export interface FaroClaims {
  preferred_username?: string;
  tenant_id?: string;
  member_id?: string;
  roles?: string | string[];
}

/** Reads the payload of a JWT. It verifies nothing: only the API validates the token. / Lee el payload de un JWT. No verifica nada: solo la API valida el token. */
export function decodeClaims(token: string | null, names = environment.oidc.claims): FaroClaims {
  if (!token) return {};
  try {
    const payload = (token.split('.')[1] ?? '').replace(/-/g, '+').replace(/_/g, '/');
    const json = new TextDecoder().decode(Uint8Array.from(atob(payload), (c) => c.charCodeAt(0)));
    const claims = JSON.parse(json) as Record<string, unknown>;
    // Entra ID sends directory-extension claims as one-element arrays: take the first value (FE-17). / Entra ID manda los claims de extensión como arreglos de un elemento: se toma el primero (FE-17).
    const one = (v: unknown) => (Array.isArray(v) ? (v[0] as string | undefined) : (v as string | undefined));
    return {
      ...claims,
      tenant_id: one(claims[names.tenant]) ?? one(claims['tenant_id']),
      member_id: one(claims[names.member]) ?? one(claims['member_id']),
    } as FaroClaims;
  } catch {
    return {};
  }
}

export function isStaffRole(roles: string[]): boolean {
  return roles.includes(ROLE.Operator) || roles.includes(ROLE.TenantAdmin);
}
