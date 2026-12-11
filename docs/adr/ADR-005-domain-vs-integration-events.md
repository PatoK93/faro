# ADR-005: Events between modules: in-process now, integration events later / Eventos entre módulos: en proceso ahora, de integración después

Status: current (partly superseded: Bookings → Billing now uses the outbox, ADR-009; Notifications and SpaceChanged remain in process)

Date / Fecha: 2026-12-10 · Step / Paso: 8 (v0.8) · Spec: UC-52 · Prepares / Prepara: NFR-05 (v0.9)

## Context / Contexto

**EN:** Confirming a booking must lead to a draft invoice and a notice; cancelling must lead to a notice. Bookings must not call Billing or Notifications. Also, Tenants must tell Bookings that a space changed so availability is not served stale.
**ES:** Confirmar una reserva debe llevar a una factura Borrador y un aviso; cancelar, a un aviso. Reservas no debe llamar a Facturación ni a Notificaciones. Además, Tenants debe avisar a Reservas que un espacio cambió para no servir disponibilidad vieja.

## Decision / Decisión

**EN:** Two kinds, named on purpose. Domain-level notices inside one module stay internal. Events that cross a module boundary are **integration events**: plain records (ids, numbers, strings; no domain types) in the publisher's contract (`BookingConfirmed`, `BookingCancelled` in `Faro.Bookings.Contracts`; `SpaceChanged` in `Faro.Tenants`). In v0.8 they are delivered in process by MediatR `Publish`, after the data is saved, in the same request. Listeners: `CreateDraftInvoice` (Billing, skips a booking that already has an invoice), `RecordNotifications` (Notifications), `InvalidateAvailabilityOnSpaceChange` (Bookings).
**ES:** Dos clases, con nombre a propósito. Los avisos de dominio dentro de un módulo quedan internos. Los eventos que cruzan una frontera son **eventos de integración**: records simples (ids, números, textos; sin tipos de dominio) en el contrato del que publica. En v0.8 se entregan en proceso con `Publish` de MediatR, después de guardar, en el mismo request. Oyentes: ver arriba.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Direct calls Bookings → Billing / Llamadas directas | Couples modules; breaks UC-53. / Acopla módulos; rompe UC-53. |
| Outbox + Service Bus now / Outbox + Service Bus ya | It is v0.9 (NFR-05: no loss, no double effect). Premature without a second process. / Es v0.9. Prematuro sin un segundo proceso. |
| Raise events inside the aggregate (`booking.Events`) and dispatch on `SaveChanges` / Eventos dentro del agregado | The classic DDD form; adds a dispatch hook to the `DbContext` for two events. Revisit when events multiply. / Es la forma clásica; agrega un gancho al `DbContext` por dos eventos. Revisar cuando se multipliquen. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** A listener failing after the booking is saved (today it would turn a confirmed booking into an HTTP 500 while the data is already committed), or the first listener that talks to something outside the process: that is the signal to introduce the outbox (v0.9) so delivery is retried and idempotent.
**ES:** Un oyente que falle después de guardar la reserva (hoy convertiría una reserva confirmada en un HTTP 500 con los datos ya confirmados), o el primer oyente que hable con algo fuera del proceso: es la señal para introducir el outbox (v0.9) y que la entrega se reintente y sea idempotente.

## Best argument against / Mejor argumento en contra

**EN:** "In-process publish after commit gives you the worst of both worlds: it looks decoupled but is not atomic, so a crash between the save and the listener silently loses the invoice, and nothing tells you." Answer: correct, and it is the known limit of v0.8; it is accepted only because the listeners write to the same database and Billing is idempotent per booking. The honest fix is the outbox in the same transaction, scheduled for v0.9.
**ES:** «Publicar en proceso después del commit da lo peor de los dos mundos: parece desacoplado pero no es atómico, y una caída entre guardar y el oyente pierde la factura sin avisar». Respuesta: es correcto y es el límite conocido de v0.8; se acepta solo porque los oyentes escriben en la misma base y Facturación es idempotente por reserva. El arreglo honesto es el outbox en la misma transacción, previsto para v0.9.

## Consequences / Consecuencias

**EN:** A replayed `Idempotency-Key` now returns the booking as it stands (the stored answer holds its id), not a frozen copy of the first response; a booking confirmed in between shows as Confirmed. Recorded in `docs/domain-notes.md`.
**ES:** Una `Idempotency-Key` repetida ahora devuelve la reserva como está (la respuesta guardada contiene su id), no una copia congelada de la primera respuesta; una reserva confirmada entretanto se ve Confirmada. Anotado en `docs/domain-notes.md`.
