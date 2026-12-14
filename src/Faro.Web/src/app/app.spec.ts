import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth.service';
import { fakeAuth } from './testing/test-providers';
import { environment } from '../environments/environment';

describe('App', () => {
  const render = async (auth: ReturnType<typeof fakeAuth>) => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([]), { provide: AuthService, useValue: auth }],
    }).compileComponents();
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  };

  it('renders the four navigation links and a skip link', async () => {
    const { el } = await render(fakeAuth());
    const links = Array.from(el.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(links).toEqual(['Espacios', 'Disponibilidad', 'Nueva reserva', 'Mis reservas', 'Asistente']);
    expect(el.querySelector('a.skip')?.getAttribute('href')).toBe('#main');
  });

  it('FE-13: shows who is signed in and their role, with a logout button', async () => {
    const auth = fakeAuth({ roles: ['Operator'], member: null });
    const { el } = await render(auth);
    expect(el.querySelector('[data-testid="whoami"]')?.textContent).toContain('ana · Operator');
    (
      Array.from(el.querySelectorAll('button')).find((b) =>
        b.textContent?.includes('Cerrar sesión'),
      ) as HTMLButtonElement
    ).click();
    expect(auth.logout).toHaveBeenCalledTimes(1);
  });

  it('shows a login button when signed out', async () => {
    const auth = fakeAuth({ token: null });
    const { el } = await render(auth);
    expect(el.querySelector('[data-testid="whoami"]')).toBeNull();
    (
      Array.from(el.querySelectorAll('button')).find((b) =>
        b.textContent?.includes('Ingresar'),
      ) as HTMLButtonElement
    ).click();
    expect(auth.login).toHaveBeenCalledTimes(1);
  });

  it('warns, with an alert role, when the account has no tenant', async () => {
    const { el } = await render(fakeAuth({ tenant: null }));
    const warning = el.querySelector('[data-testid="no-tenant"]');
    expect(warning?.getAttribute('role')).toBe('alert');
  });

  it('FE-20: the footer shows the running version, which the smoke test reads / el pie muestra la versión que lee la prueba de humo', async () => {
    const { el } = await render(fakeAuth());
    const version = el.querySelector('footer [data-testid="version"]');
    expect(version?.textContent?.trim()).toBe(`Faro ${environment.version}`);
  });
});
