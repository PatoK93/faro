import { stateFromToken } from './auth';
import { MEMBER, STAFF } from '../test/render';

describe('stateFromToken', () => {
  it('a member has a member id and is not staff', () => {
    expect(stateFromToken(MEMBER)).toMatchObject({ isLoggedIn: true, userName: 'ana', tenantId: 'T1', memberId: 'M1', isStaff: false });
  });
  it('an operator is staff and has no member id (FE-13)', () => {
    expect(stateFromToken(STAFF)).toMatchObject({ isStaff: true, memberId: null });
  });
  it('no token means no session', () => {
    expect(stateFromToken(null)).toMatchObject({ isLoggedIn: false, tenantId: null, roles: [] });
  });
});
