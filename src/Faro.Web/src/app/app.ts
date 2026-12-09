import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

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
      </nav>
    </header>
    <main id="main" tabindex="-1"><router-outlet /></main>
  `,
})
export class App {}
