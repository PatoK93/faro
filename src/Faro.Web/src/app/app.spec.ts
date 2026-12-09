import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';

describe('App', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([])],
    }).compileComponents(),
  );

  it('renders the four navigation links and a skip link', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const links = Array.from(el.querySelectorAll('nav a')).map((a) => a.textContent?.trim());
    expect(links).toEqual(['Espacios', 'Disponibilidad', 'Nueva reserva', 'Mis reservas']);
    expect(el.querySelector('a.skip')?.getAttribute('href')).toBe('#main');
  });
});
