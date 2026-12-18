import { useEffect } from 'react';
import { NavLink, Navigate, Outlet, Route, Routes, useLocation } from 'react-router';
import { useAuth } from './core/auth';
import { CatalogProvider } from './core/catalog';
import { environment } from './core/env';
import { AssistantPage } from './features/assistant/AssistantPage';
import { AvailabilityPage } from './features/availability/AvailabilityPage';
import { NewBookingPage } from './features/booking/NewBookingPage';
import { MyBookingsPage } from './features/bookings/MyBookingsPage';
import { SpacesPage } from './features/spaces/SpacesPage';
import { MaintenancePage } from './features/staff/MaintenancePage';
import { MonthlyFeesPage } from './features/staff/MonthlyFeesPage';

const staffLinks = [
  ['/mantenimiento', 'Mantenimiento'],
  ['/cuotas', 'Cuotas'],
] as const;

const links = [
  ['/espacios', 'Espacios'],
  ['/disponibilidad', 'Disponibilidad'],
  ['/reservar', 'Nueva reserva'],
  ['/mis-reservas', 'Mis reservas'],
  ['/asistente', 'Asistente'],
] as const;

/** FE-11: no screen with data without a session; the user goes to the identity provider and comes back to the screen they asked for. / FE-11: ninguna pantalla con datos sin sesión; el usuario va al proveedor de identidad y vuelve a la pantalla pedida. */
function Protected() {
  const auth = useAuth();
  const loc = useLocation();
  const back = loc.pathname + loc.search;
  useEffect(() => {
    if (auth.ready && !auth.isLoggedIn) auth.login(back);
  }, [auth.ready, auth.isLoggedIn]); // eslint-disable-line react-hooks/exhaustive-deps
  if (!auth.isLoggedIn) {
    return auth.loginFailed ? (
      <div className="alert" role="alert" data-testid="login-failed">
        <strong>No pudimos conectar con el ingreso</strong>
        <p>El proveedor de identidad no responde. Intentá de nuevo en unos minutos.</p>
        <button type="button" onClick={() => auth.login(back)}>
          Reintentar
        </button>
      </div>
    ) : (
      <p role="status">Redirigiendo al ingreso…</p>
    );
  }
  return (
    <CatalogProvider>
      <Outlet />
    </CatalogProvider>
  );
}

export function App() {
  const auth = useAuth();
  return (
    <>
      <a className="skip" href="#main">
        Ir al contenido
      </a>
      <header>
        <span className="brand">Faro</span>
        <nav aria-label="Principal">
          {[...links, ...(auth.isStaff ? staffLinks : [])].map(([to, text]) => (
            <NavLink key={to} to={to} className={({ isActive }) => (isActive ? 'active' : undefined)}>
              {text}
            </NavLink>
          ))}
        </nav>
        <div className="account">
          {auth.isLoggedIn ? (
            <>
              <span data-testid="whoami">
                {auth.userName} · {auth.roles.join(', ')}
              </span>
              <button type="button" className="secondary" onClick={() => auth.logout()}>
                Cerrar sesión
              </button>
            </>
          ) : (
            <button type="button" onClick={() => auth.login()}>
              Ingresar
            </button>
          )}
        </div>
      </header>
      {auth.isLoggedIn && !auth.tenantId && (
        <p className="alert" role="alert" data-testid="no-tenant">
          Tu cuenta no tiene un tenant asignado. Pedile a un administrador que la configure.
        </p>
      )}
      <main id="main" tabIndex={-1}>
        <Routes>
          <Route element={<Protected />}>
            <Route path="/" element={<Navigate to="/espacios" replace />} />
            <Route path="/espacios" element={<SpacesPage />} />
            <Route path="/disponibilidad" element={<AvailabilityPage />} />
            <Route path="/reservar" element={<NewBookingPage />} />
            <Route path="/mis-reservas" element={<MyBookingsPage />} />
            <Route path="/asistente" element={<AssistantPage />} />
            <Route path="/mantenimiento" element={<MaintenancePage />} />
            <Route path="/cuotas" element={<MonthlyFeesPage />} />
            <Route path="*" element={<Navigate to="/espacios" replace />} />
          </Route>
        </Routes>
      </main>
      <footer>
        {/* Shown so the post-deploy smoke test can check which build is running (FE-20). / Se muestra para que la prueba de humo vea qué build corre (FE-20). */}
        <small data-testid="version">Faro {environment.version}</small>
      </footer>
    </>
  );
}
