# Angular vs React in Faro / Angular y React en Faro

Status: current

**EN:** Step 23 (v0.23). Faro has two fronts over the same API, the same Keycloak client and the same generated-client idea: `src/Faro.Web` (Angular 22) and `web-react/` (React 19 + Vite + React Router). Both show the same bookings (FE-27, proved by `src/Faro.Web/e2e-react/react.spec.ts`). This note compares how each one solves the same things. Decision record: `docs/adr/ADR-021-react-second-front.md`.
**ES:** Paso 23 (v0.23). Faro tiene dos fronts sobre la misma API, el mismo cliente de Keycloak y la misma idea de cliente generado: `src/Faro.Web` (Angular 22) y `web-react/` (React 19 + Vite + React Router). Los dos muestran las mismas reservas (FE-27). Esta nota compara cómo resuelve cada uno lo mismo.

## 1. Same problem, two answers / El mismo problema, dos respuestas

| Concern / Tema | Angular | React |
|---|---|---|
| API client / Cliente de la API | NSwag `Angular` template: class over `HttpClient`, returns `Observable` (`src/Faro.Web/src/app/api`) | NSwag `Fetch` template: class over `fetch`, returns `Promise` (`web-react/src/api`). Same `openapi.v1.json`; CI fails if either is stale (NFR-96) |
| Cross-cutting HTTP (token, 401 renewal, errors) / Transversal HTTP | Two `HttpInterceptorFn` (`auth.interceptor.ts`, `problem.interceptor.ts`) | One transport object under the client (`core/api.ts`): there are no interceptors in `fetch`, so the same two jobs are one function |
| Session / Sesión | `AuthService` (`@Service`, signals, `angular-oauth2-oidc`) | `AuthProvider` + `useAuth()` (context, `oidc-client-ts`); pure `stateFromToken` |
| Dependency injection / Inyección | `inject()`, `@Service()` | Context + hooks (`useApi`, `useCatalog`); tests swap the context value |
| Loading data / Cargar datos | `rxResource({ params, stream })` | `useAsync(fn, deps)` (own hook, ~30 lines): same idea, state in → request out, `loading` and `error` as values, late answers ignored |
| Forms / Formularios | Signal Forms (`form()`, `min`, `required`, `submit`) | Controlled inputs with `useState`; validation is a plain derived value |
| Derived state / Estado derivado | `computed()`, `linkedSignal()` | Values computed during render; `useMemo` only when needed |
| Routing and guard / Rutas y guard | `canActivate` + lazy `loadComponent` | `<Route element={<Protected/>}>` layout route; one bundle (407 kB, 110 kB gzip) |
| Query string → screen / Query string a pantalla | `withComponentInputBinding` (inputs) | `useSearchParams()` |
| Change detection / Detección de cambios | Zoneless, signals tell what changed | Re-render of the component and its children on state change; the compiler is not used here |

## 2. State / Estado

**EN:** Both keep state close to the screen: Angular in signals (`signal`, `computed`, `linkedSignal`), React in `useState`. Neither needs a global store: the only shared state is the session and the catalog (tenant, spaces, time zones), and each is a context/service read through one accessor. A store (NgRx, Redux, Zustand) would only add a second place where the truth lives. The big difference is *who recomputes*: Angular knows which signal changed and updates only what reads it; React re-runs the component function and decides afterwards what changed in the DOM. `useAsync` therefore needs an explicit dependency list (`[api, tenantId, type…]`) where `rxResource` tracks its signals alone: forgetting one is the typical React bug.
**ES:** Los dos mantienen el estado cerca de la pantalla: Angular en signals, React en `useState`. Ninguno necesita un store global: lo único compartido es la sesión y el catálogo, cada uno detrás de un solo acceso. Un store sumaría un segundo lugar donde vive la verdad. La diferencia grande es *quién recalcula*: Angular sabe qué signal cambió y actualiza solo lo que la lee; React vuelve a correr la función del componente. Por eso `useAsync` pide una lista de dependencias explícita donde `rxResource` rastrea sus signals solo: olvidar una es el bug típico de React.

## 3. Lifecycle / Ciclo de vida

**EN:** Angular: constructor/`inject` run once, `rxResource` cancels and restarts by itself, and the sign-in is done in `provideAppInitializer` before the first screen. React: the function runs on every render, effects run after paint and clean up before the next one (`useAsync` marks the previous request stale in its cleanup), and the sign-in is done in `AuthProvider` before it renders any child. One React-only trap taught by this step: in development `StrictMode` mounts every effect twice, and the authorization `code` in the address bar can be exchanged only once, so the start-up is kept in a `useRef` promise (`core/auth.tsx`).
**ES:** Angular: el constructor corre una vez, `rxResource` cancela y reinicia solo, y el ingreso se hace en `provideAppInitializer` antes de la primera pantalla. React: la función corre en cada render, los efectos corren después de pintar y limpian antes del siguiente (`useAsync` marca vieja la petición anterior), y el ingreso se hace en `AuthProvider` antes de dibujar hijos. Una trampa solo de React: `StrictMode` monta cada efecto dos veces en desarrollo y el `code` de la barra solo se canjea una vez, así que el arranque queda en una promesa guardada con `useRef`.

## 4. Tests / Pruebas

| | Angular | React |
|---|---|---|
| Runner | Vitest through `ng test` (jsdom) | Vitest directly (jsdom), `vite.config.ts` |
| Component tests / De componentes | `TestBed` + fake `FaroApiClient` via providers, `settle()` helper | Testing Library `render` + fake client in a context (`test/render.tsx`); queries by role and label, like the user |
| Count / Cantidad | 77 unit tests | 55 unit and component tests |
| End to end | Playwright, 4200 | The same booking, a11y and assistant specs run unchanged against 4300 (project `shared`) + React-only specs (login, FE-27) |
| Accessibility / Accesibilidad | axe in `e2e/a11y.spec.ts` | the same file, same pages, same rules (FE-29) |

**EN:** Because both fronts use the same Spanish labels, roles and `data-testid`s, one e2e spec proves both: that is the cheapest contract test between two fronts and it is why the screens were kept visually identical. Component tests in both fronts avoid the real network; the e2e run uses the real API, SQL Server, Billing and Keycloak.
**ES:** Como los dos fronts usan los mismos textos, roles y `data-testid`, un solo spec de punta a punta prueba a ambos: es la prueba de contrato más barata entre dos fronts y por eso las pantallas quedaron idénticas.

## 5. What did not carry over / Lo que no se portó

**EN:** Next.js (TD-59, only a lab). Browser telemetry (TD-58) and Helm and CD for React (TD-57) were ported on 2026-12-20 (gaps step 23, v0.33). RxJS and NgRx are concept only (nobody asks for them in the job postings of the roadmap); the only RxJS left in Angular is the generated client, the interceptors and the library event stream, which `toSignal` now turns into a signal.
**ES:** No se portó Next.js (solo lab). La telemetría del navegador (TD-58) y Helm/CD de React (TD-57) se portaron el 2026-12-20 (gaps paso 23, v0.33). RxJS y NgRx quedan como concepto.

## 6. Angular modernization audit / Auditoría de modernización de Angular (UC-189)

**EN:** The front was already modern (Angular 22, zoneless, `@Service`, signal forms, `@if`/`@for`, `rxResource`, lazy routes, Vitest). What step 23 changed: `AuthService` no longer subscribes by hand to the OAuth library events: `toSignal(oauth.events)` feeds a `linkedSignal` for the token, with a new test (renewal arrives without a manual subscription). What was left as is and why: `httpResource` needs a URL, but the generated client builds its own requests (kept: one contract for both fronts); `rxResource` stays for the same reason.
**ES:** El front ya era moderno. Lo que cambió: `AuthService` ya no se suscribe a mano a los eventos de la librería OAuth (`toSignal` + `linkedSignal`), con una prueba nueva. Se dejó `rxResource` porque `httpResource` necesita una URL y el cliente generado arma sus propios pedidos.
