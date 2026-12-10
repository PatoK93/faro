# ADR-003: Modular monolith with one project per module / Monolito modular con un proyecto por módulo

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 8 (v0.8) · Spec: UC-50, UC-53, NFR-04

## Context / Contexto

**EN:** Until v0.7 Faro was `Faro.Domain` (all rules) plus `Faro.Api` (one 531-line `FaroService`, one `DbContext`). It works, but nothing stops billing code from reaching into booking internals, and the next releases add billing and notifications. We need boundaries that the compiler and the CI enforce.
**ES:** Hasta v0.7 Faro era `Faro.Domain` (todas las reglas) más `Faro.Api` (un `FaroService` de 531 líneas, un `DbContext`). Funciona, pero nada impide que el código de facturación toque el interior de reservas, y los próximos releases suman facturación y notificaciones. Hacen falta fronteras que el compilador y el CI hagan cumplir.

## Decision / Decisión

**EN:** One deployable (the API), four modules, each its own project: `Faro.Tenants` (catalog and members), `Faro.Bookings` (bookings, pricing, refunds, availability, expiry), `Faro.Billing`, `Faro.Notifications`; plus `Faro.SharedKernel` (ids, `TimeInterval`, `DomainException`, shared exceptions) and `Faro.Bookings.Contracts` (the events Bookings publishes). `Faro.Api` is the host: endpoints, EF mapping, migrations and wiring. Inside a module: `Domain/` (pure rules, no EF, no web) and `Application/` (use cases, ports). Allowed references: Tenants → SharedKernel; Bookings → SharedKernel, Tenants, Contracts; Billing and Notifications → SharedKernel, Contracts. Tenants is upstream of Bookings (customer/supplier in the context map). The single `FaroDbContext` implements one port per module (`ITenantsDb`, `IBookingsDb`, …) with one SQL schema per module (`tenants`, `bookings`, `billing`, `notifications`).
**ES:** Un solo desplegable (la API), cuatro módulos, cada uno un proyecto: `Faro.Tenants` (catálogo y miembros), `Faro.Bookings` (reservas, precio, reembolsos, disponibilidad, vencimiento), `Faro.Billing`, `Faro.Notifications`; más `Faro.SharedKernel` (ids, `TimeInterval`, `DomainException`, excepciones compartidas) y `Faro.Bookings.Contracts` (los eventos que publica Reservas). `Faro.Api` es el anfitrión: endpoints, mapeo EF, migraciones y cableado. Dentro de un módulo: `Domain/` (reglas puras, sin EF ni web) y `Application/` (casos de uso, puertos). Referencias permitidas: arriba. Tenants está aguas arriba de Reservas (cliente/proveedor en el mapa de contextos). El único `FaroDbContext` implementa un puerto por módulo con un esquema SQL por módulo.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Folders inside `Faro.Api` / Carpetas dentro de `Faro.Api` | Nothing stops a `using`; only a convention. / Nada impide un `using`; solo es convención. |
| Microservices / Microservicios | One developer, one database, no independent scaling or deploy need: network, retries and distributed data for no gain. / Una persona, una base, sin necesidad de escalar o desplegar por separado: red, reintentos y datos distribuidos sin ganancia. |
| One `DbContext` per module / Un `DbContext` por módulo | Cleaner on paper, but splits migrations and the SERIALIZABLE transaction that locks space and member rows (ADR-002). / Más limpio en el papel, pero parte las migraciones y la transacción SERIALIZABLE que bloquea espacio y miembro (ADR-002). |
| Classic layers (Domain, Application, Infrastructure) for the whole app / Capas clásicas para toda la app | Separates by technical role, so one feature touches every project and modules stay implicit. / Separa por rol técnico: cada cambio toca todos los proyectos y los módulos quedan implícitos. |
| Strangler fig / Strangler fig | Explained, not applied: there is no legacy monolith to migrate away from. Revisit if Faro ever absorbs one. / Se explica, no se aplica: no hay un monolito heredado del cual migrar. Revisar si Faro absorbe uno. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** A module that needs its own release cadence, scaling (for example Notifications under load), or a team of its own; or p95 latency dominated by contention on the shared database. Then that module becomes a service and its events travel over a queue (v0.9 prepares this).
**ES:** Un módulo que necesite su propio ritmo de releases, escalado (por ejemplo Notificaciones bajo carga) o un equipo propio; o una latencia p95 dominada por contención en la base compartida. Entonces ese módulo pasa a servicio y sus eventos viajan por una cola (v0.9 lo prepara).

## Best argument against / Mejor argumento en contra

**EN:** "Billing and Notifications are empty skeletons: six projects for about 3,500 lines is ceremony, and a folder convention plus one architecture test would give 90% of the value." Answer: the cost is mostly in the first split; the compiler (not a test) now proves Tenants depends on nothing and Billing never sees booking internals, and v0.9 fills those two modules with real logic. If v0.9 did not come, merging them back would be cheap.
**ES:** «Facturación y Notificaciones son esqueletos vacíos: seis proyectos para unas 3.500 líneas es ceremonia, y una convención de carpetas más un test de arquitectura daría el 90% del valor». Respuesta: el costo está sobre todo en la primera división; ahora el compilador (no un test) prueba que Tenants no depende de nada y que Facturación nunca ve el interior de Reservas, y v0.9 llena esos dos módulos con lógica real. Si v0.9 no llegara, volver a unirlos sería barato.

## Consequences / Consecuencias

**EN:** Each module's rules are tested and mutation-tested in its own project; `Faro.Architecture.Tests` fails the build on a forbidden reference (UC-53). Cost: one more indirection (ports) and a schema move for existing tables (migration `ModularSchemas`, data kept). Not applied from the roadmap: MediatR as a mandatory dependency (see ADR-004 for its license) and microservices.
**ES:** Las reglas de cada módulo se prueban y se mutan en su proyecto; `Faro.Architecture.Tests` rompe el build ante una referencia prohibida (UC-53). Costo: una indirección más (puertos) y mover de esquema las tablas existentes (migración `ModularSchemas`, datos conservados). No aplicado del roadmap: MediatR como dependencia obligatoria (ver licencia en ADR-004) y microservicios.
