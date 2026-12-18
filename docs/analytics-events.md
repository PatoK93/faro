# Analytics events / Eventos de analytics

Status: current

**EN:** Faro v0.24 publishes one `BookingStatusChanged` (version 1) message on the queue `analytics.events` for every booking status change. The sister project `../faro-analytics` reads them. This page is the producer side of the contract; the consumer side is `faro-analytics/docs/data-contract.yaml`.
**ES:** Faro v0.24 publica un mensaje `BookingStatusChanged` (versión 1) en la cola `analytics.events` por cada cambio de estado de una reserva. El proyecto hermano `../faro-analytics` los lee. Esta página es el lado productor del contrato; el lado consumidor es `faro-analytics/docs/data-contract.yaml`.

## When it is sent / Cuándo se envía

| Status / Estado | Where / Dónde | Code |
|---|---|---|
| `Confirmed` | payment approved and booking confirmed (saga step 3) / pago aprobado y reserva confirmada | `PaymentApprovedHandler` |
| `Cancelled` | member or operator cancels; payment rejected or timed out while Pending; compensation after a late payment / cancelan miembro u operador; pago rechazado o vencido en Pendiente; compensación | `CancelBookingHandler`, `PaymentFailure`, `PaymentApprovedHandler` |
| `CheckedIn` | check-in / check-in | `CheckInBookingHandler` |
| `Expired`, `NoShow` | the periodic sweep (BR-09, BR-11) / el barrido periódico | `SweepOverdueHandler` |

**EN:** `AnalyticsEvents.EnqueueAsync` writes the message to the outbox **before** the `SaveChanges` that stores the change, so both commit in one transaction (NFR-99). If the broker is down, the booking still works and the message goes out when it is back. Nothing inside Faro reads the queue; the saga does not depend on it.
**ES:** `AnalyticsEvents.EnqueueAsync` escribe el mensaje en el outbox **antes** del `SaveChanges` que guarda el cambio, así los dos se confirman en una transacción (NFR-99). Si el broker está caído, la reserva funciona igual y el mensaje sale al volver. Nada dentro de Faro lee la cola; la saga no depende de ella.

## Shape / Forma

Envelope: the same `MessageEnvelope` as every Faro message (`messageId`, `type`, `version`, `tenantId`, `correlationId`, `payload` as a JSON string, `sentAt`, `traceParent`). Payload (camelCase), exactly these 18 fields, checked by `AnalyticsEventsTests` (NFR-100):

`tenantId, bookingId, memberId, locationId, locationName, spaceId, spaceName, spaceType, status, startsAt, endsAt, attendees, net, vat, total, currency, refundAmount, occurredAt`

**EN:** No name, email or free text of a person (the cancellation reason is not sent). `memberId` is a random GUID (BR-41). Times are UTC. `currency` is `Ars` or `Usd`. A breaking change (rename, remove, change meaning) is a new message version, never an edit of version 1: add the record, enqueue both during a transition, and move the consumer.
**ES:** Sin nombre, correo ni texto libre de una persona (el motivo de cancelación no se envía). `memberId` es un GUID al azar (BR-41). Horas en UTC. Un cambio incompatible es una versión nueva del mensaje, nunca editar la versión 1.

## Where it is declared / Dónde se declara

- Contract / Contrato: `src/Faro.Bookings.Contracts/AnalyticsEvents.cs`.
- Queue / Cola: `tools/servicebus/Config.json` (emulator, TTL 1 h, the emulator's maximum), `deploy/terraform/modules/messaging/main.tf` (SQS), `deploy/bicep/modules/servicebus.bicep` (written and validated, never deployed).
- Tests / Pruebas: `tests/Faro.Api.Tests/AnalyticsEventsTests.cs` (UC-191, UC-192, NFR-99, NFR-100).
- Run the whole chain / Correr toda la cadena: `../faro-analytics/run.ps1 -WithFaro`.
