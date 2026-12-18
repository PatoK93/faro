import { render, screen } from '@testing-library/react';
import type { UserManager } from 'oidc-client-ts';
import { AuthProvider, useAuth } from './auth';
import { fakeToken } from '../test/render';

const token = fakeToken({ preferred_username: 'ana', tenant_id: 'T1', member_id: 'M1', roles: ['Member'] });

function fakeManager(over: Record<string, unknown> = {}) {
  const events = { addUserLoaded: vi.fn(), addUserUnloaded: vi.fn(), addAccessTokenExpired: vi.fn(), removeUserLoaded: vi.fn(), removeUserUnloaded: vi.fn(), removeAccessTokenExpired: vi.fn() };
  return { events, getUser: vi.fn(async () => null), signinCallback: vi.fn(), signinRedirect: vi.fn(), signoutRedirect: vi.fn(), signinSilent: vi.fn(), ...over } as unknown as UserManager;
}

function Probe() {
  const a = useAuth();
  // What a router would read the moment it mounts. / Lo que lee un router en el instante en que se monta.
  return <p data-testid="probe">{`${a.userName}|${window.location.pathname}${window.location.search}`}</p>;
}

describe('AuthProvider (UC-184)', () => {
  afterEach(() => window.history.replaceState({}, '', '/'));

  it('exchanges the code once, goes back to the screen that was asked for and only then renders the app', async () => {
    window.history.pushState({}, '', '/?code=abc&state=xyz');
    const manager = fakeManager({ signinCallback: vi.fn(async () => ({ access_token: token, expired: false, state: '/reservar?spaceId=S1' })) });
    render(
      <AuthProvider manager={manager}>
        <Probe />
      </AuthProvider>,
    );
    expect(await screen.findByTestId('probe')).toHaveTextContent('ana|/reservar?spaceId=S1');
    expect(manager.signinCallback).toHaveBeenCalledTimes(1);
  });

  it('restores a session kept in sessionStorage', async () => {
    const manager = fakeManager({ getUser: vi.fn(async () => ({ access_token: token, expired: false })) });
    render(
      <AuthProvider manager={manager}>
        <Probe />
      </AuthProvider>,
    );
    expect(await screen.findByTestId('probe')).toHaveTextContent('ana|/');
  });

  it('a provider that is down leaves the app signed out instead of blank', async () => {
    const manager = fakeManager({ getUser: vi.fn(async () => Promise.reject(new Error('down'))) });
    render(
      <AuthProvider manager={manager}>
        <Probe />
      </AuthProvider>,
    );
    expect(await screen.findByTestId('probe')).toHaveTextContent('null|/');
  });
});
