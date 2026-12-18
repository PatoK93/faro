import { decodeClaims, isStaffRole } from './claims';
import { fakeToken } from '../test/render';

describe('decodeClaims (FE-13, FE-17)', () => {
  it('reads the claims the API reads', () => {
    const c = decodeClaims(fakeToken({ preferred_username: 'ana', tenant_id: 'T', member_id: 'M', roles: ['Member'] }));
    expect(c).toMatchObject({ preferred_username: 'ana', tenant_id: 'T', member_id: 'M' });
  });

  it('takes the first value of a one-element array (Entra ID extension claims) and the configured names', () => {
    const c = decodeClaims(fakeToken({ 'ext_tenant': ['T9'], member_id: 'M1' }), { tenant: 'ext_tenant', member: 'ext_member' });
    expect(c.tenant_id).toBe('T9');
    expect(c.member_id).toBe('M1');
  });

  it('answers empty for no token or garbage', () => {
    expect(decodeClaims(null)).toEqual({});
    expect(decodeClaims('not-a-jwt')).toEqual({});
  });

  it('knows who is staff', () => {
    expect(isStaffRole(['Member'])).toBe(false);
    expect(isStaffRole(['Operator'])).toBe(true);
    expect(isStaffRole(['TenantAdmin'])).toBe(true);
  });
});
