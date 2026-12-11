# ADR-007: Billing becomes its own service / Facturación pasa a ser un servicio aparte

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 9 (v0.9) · Spec: UC-60

## Context / Contexto

**EN:** Billing was a module inside the API process since v0.8 (ADR-003). Step 9 needs a second process to make messaging honest: a payment provider is slow and unreliable, charging must not share a failure domain or a deploy with taking reservations, and Billing owns money data that should live apart.
**ES:** Facturación era un módulo dentro del proceso de la API desde v0.8 (ADR-003). El paso 9 necesita un segundo proceso para que la mensajería sea honesta: un proveedor de pagos es lento e inestable, cobrar no debe compartir dominio de falla ni despliegue con tomar reservas, y Facturación es dueña de datos de dinero que conviene tener aparte.

## Decision / Decisión

**EN:** Billing is extracted to `services/Faro.Billing.Service` with its own database (`FaroBilling`, same SQL Server) and process. The module library `Faro.Billing` keeps the domain and handlers. Bookings and Billing talk only through messages (contracts in `Faro.Billing.Contracts`) on two Service Bus queues; the API reads invoices over HTTP through a resilient client. The API no longer references Billing (checked by architecture tests, NFR-23). Notifications stays in the monolith.
**ES:** Facturación se extrae a `services/Faro.Billing.Service` con su propia base (`FaroBilling`, mismo SQL Server) y proceso. La biblioteca `Faro.Billing` conserva el dominio y los manejadores. Reservas y Facturación se hablan solo por mensajes (contratos en `Faro.Billing.Contracts`) en dos colas de Service Bus; la API lee facturas por HTTP con un cliente resiliente. La API ya no referencia Facturación (lo verifican las pruebas de arquitectura, NFR-23). Notificaciones sigue en el monolito.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Keep Billing in the monolith with in-process events / Dejarla en el monolito | No second process, so no real failure modes to demonstrate or fix. / Sin segundo proceso no hay fallas reales que mostrar ni resolver. |
| Extract Notifications instead / Extraer Notificaciones | Lower value: it has no money, no external provider and no strong consistency need. / Menos valor: no tiene dinero, proveedor externo ni necesidad de consistencia fuerte. |
| Same database, separate process / Misma base, otro proceso | Shares tables, so the boundary is fiction. / Comparte tablas: la frontera sería ficción. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** If the team stays one person and one deploy per week, the operational cost (two processes, two databases, a broker) outweighs the isolation; a modular monolith with an outbox would be enough.
**ES:** Si el equipo sigue siendo una persona y un despliegue por semana, el costo operativo (dos procesos, dos bases, un broker) supera al aislamiento; un monolito modular con outbox alcanzaría.

## Best argument against / Mejor argumento en contra

**EN:** "You turned a function call into a distributed system for a toy payment." Answer: yes; that is the point of the step, and the extraction is justified by the failure domain of the provider, not by scale. The price is real: eventual consistency, a saga, and tests that need two hosts.
**ES:** «Convertiste una llamada a función en un sistema distribuido por un pago de juguete». Respuesta: sí; es el objetivo del paso, y la extracción se justifica por el dominio de falla del proveedor, no por escala. El precio es real: consistencia eventual, una saga y pruebas con dos hosts.

## Consequences / Consecuencias

**EN:** The v0.8 draft invoices (synthetic data) are dropped by the migration. BR-52 (credit note) is not built. Local development needs the Service Bus emulator (`tools/servicebus`) and the Billing service running.
**ES:** Las facturas en borrador de v0.8 (datos sintéticos) las elimina la migración. BR-52 (nota de crédito) no se construye. El desarrollo local necesita el emulador de Service Bus (`tools/servicebus`) y el servicio de Facturación corriendo.
