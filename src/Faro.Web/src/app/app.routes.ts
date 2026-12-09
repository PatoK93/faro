import { Routes } from '@angular/router';

// Lazy-loaded features: each screen is its own chunk. / Features con carga diferida: cada pantalla es su propio chunk.
export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'espacios' },
  {
    path: 'espacios',
    title: 'Espacios · Faro',
    loadComponent: () => import('./features/spaces/spaces.page').then((m) => m.SpacesPage),
  },
  {
    path: 'disponibilidad',
    title: 'Disponibilidad · Faro',
    loadComponent: () =>
      import('./features/availability/availability.page').then((m) => m.AvailabilityPage),
  },
  {
    path: 'reservar',
    title: 'Nueva reserva · Faro',
    loadComponent: () =>
      import('./features/booking/new-booking.page').then((m) => m.NewBookingPage),
  },
  {
    path: 'mis-reservas',
    title: 'Mis reservas · Faro',
    loadComponent: () =>
      import('./features/bookings/my-bookings.page').then((m) => m.MyBookingsPage),
  },
  { path: '**', redirectTo: 'espacios' },
];
