import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { App } from './App';
import { ApiContext } from './core/api-context';
import { AuthContext } from './core/auth';
import { fakeAuth, MEMBER } from './test/render';

const api = {
  getTenant: async () => ({ currency: 'Ars' }),
  listLocations: async () => ({ total: 0, items: [] }),
  listSpaces: async () => ({ total: 0, items: [] }),
} as never;

const mount = (auth: ReturnType<typeof fakeAuth>, route = '/espacios') =>
  render(
    <AuthContext.Provider value={auth}>
      <ApiContext.Provider value={api}>
        <MemoryRouter initialEntries={[route]}>
          <App />
        </MemoryRouter>
      </ApiContext.Provider>
    </AuthContext.Provider>,
  );

describe('App (FE-11, FE-13, FE-20)', () => {
  it('without a session no screen with data shows: it goes to the identity provider and remembers where', () => {
    const login = vi.fn();
    mount(fakeAuth(null, { login }), '/mis-reservas?x=1');
    expect(screen.getByRole('status')).toHaveTextContent('Redirigiendo al ingreso…');
    expect(login).toHaveBeenCalledWith('/mis-reservas?x=1');
    expect(screen.queryByRole('heading', { name: 'Mis reservas' })).toBeNull();
  });

  it('says so, with a retry, when the provider cannot be reached', async () => {
    const login = vi.fn();
    mount(fakeAuth(null, { login, loginFailed: true }));
    expect(screen.getByTestId('login-failed')).toHaveTextContent('No pudimos conectar con el ingreso');
    login.mockClear();
    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }));
    expect(login).toHaveBeenCalledWith('/espacios');
  });

  it('with a session shows who you are, the nav and the version', async () => {
    mount(fakeAuth(MEMBER));
    expect(await screen.findByRole('heading', { name: 'Espacios' })).toBeInTheDocument();
    expect(screen.getByTestId('whoami')).toHaveTextContent('ana · Member');
    expect(screen.getByRole('link', { name: 'Mis reservas' })).toHaveAttribute('href', '/mis-reservas');
    expect(screen.getByTestId('version')).toHaveTextContent('Faro');
  });

  it('warns when the account has no tenant (FE-13)', () => {
    mount(fakeAuth(MEMBER, { tenantId: null }));
    expect(screen.getByTestId('no-tenant')).toBeInTheDocument();
  });
});
