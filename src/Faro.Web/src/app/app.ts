import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { environment } from '../environments/environment';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <a class="skip" href="#main">Ir al contenido</a>
    <header>
      <span class="brand">Faro</span>
      <nav aria-label="Principal">
        <a routerLink="/espacios" routerLinkActive="active" ariaCurrentWhenActive="page"
          >Espacios</a
        >
        <a routerLink="/disponibilidad" routerLinkActive="active" ariaCurrentWhenActive="page"
          >Disponibilidad</a
        >
        <a routerLink="/reservar" routerLinkActive="active" ariaCurrentWhenActive="page"
          >Nueva reserva</a
        >
        <a routerLink="/mis-reservas" routerLinkActive="active" ariaCurrentWhenActive="page"
          >Mis reservas</a
        >
        <a routerLink="/asistente" routerLinkActive="active" ariaCurrentWhenActive="page"
          >Asistente</a
        >
        @if (auth.isStaff()) {
          <a routerLink="/mantenimiento" routerLinkActive="active" ariaCurrentWhenActive="page"
            >Mantenimiento</a
          >
          <a routerLink="/cuotas" routerLinkActive="active" ariaCurrentWhenActive="page"
            >Cuotas</a
          >
        }
      </nav>
      <div class="account">
        @if (auth.isLoggedIn()) {
          <span data-testid="whoami">{{ auth.userName() }} · {{ auth.roles().join(', ') }}</span>
          <button type="button" class="secondary" (click)="auth.logout()">Cerrar sesión</button>
        } @else {
          <button type="button" (click)="auth.login()">Ingresar</button>
        }
      </div>
    </header>
    @if (auth.isLoggedIn() && !auth.tenantId()) {
      <p class="alert" role="alert" data-testid="no-tenant">
        Tu cuenta no tiene un tenant asignado. Pedile a un administrador que la configure.
      </p>
    }
    <main id="main" tabindex="-1"><router-outlet /></main>
    <footer>
      <small data-testid="version">Faro {{ version }}</small>
    </footer>
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
  // Shown so the post-deploy smoke test can check which build is running (FE-20). / Se muestra para que la prueba de humo vea qué build corre (FE-20).
  protected readonly version = environment.version;
}
