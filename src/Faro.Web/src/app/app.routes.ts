import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

// Lazy-loaded features: each screen is its own chunk. / Features con carga diferida: cada pantalla es su propio chunk.
// Every screen shows data of a tenant, so every route is behind the guard (FE-11). / Toda pantalla muestra datos de un tenant, así que toda ruta está detrás del guard (FE-11).
const screens: Routes = [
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
  {
    path: 'asistente',
    title: 'Asistente · Faro',
    loadComponent: () => import('./features/assistant/assistant.page').then((m) => m.AssistantPage),
  },
  {
    path: 'mantenimiento',
    title: 'Mantenimiento · Faro',
    loadComponent: () =>
      import('./features/staff/maintenance.page').then((m) => m.MaintenancePage),
  },
  {
    path: 'cuotas',
    title: 'Cuotas mensuales · Faro',
    loadComponent: () =>
      import('./features/staff/monthly-fees.page').then((m) => m.MonthlyFeesPage),
  },
  { path: '**', redirectTo: 'espacios' },
];

export const routes: Routes = [{ path: '', canActivate: [authGuard], children: screens }];
