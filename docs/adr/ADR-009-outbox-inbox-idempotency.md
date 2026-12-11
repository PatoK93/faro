# ADR-009: Outbox, inbox and idempotent consumers on the Azure SDK / Outbox, inbox y consumidores idempotentes sobre el SDK de Azure

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 9 (v0.9) · Spec: UC-62, UC-63, UC-64 · NFR-05

## Context / Contexto

**EN:** Service Bus delivers at least once. Saving data and sending a message are two operations: a crash between them loses the message or sends it for a change that rolled back. A consumer may also see the same message twice.
**ES:** Service Bus entrega al menos una vez. Guardar datos y enviar un mensaje son dos operaciones: una caída entre ambas pierde el mensaje o lo envía por un cambio que se revirtió. Un consumidor también puede ver el mismo mensaje dos veces.

## Decision / Decisión

**EN:** **Outbox**: the message is a row in `Outbox` written in the same transaction as the state change; `OutboxPublisher` sends it and marks it sent (a crash after sending repeats it: fine, see inbox). **Inbox**: each consumer stores the processed `MessageId` in the same transaction as its effect and skips repeats. **Idempotent operations** underneath: the payment key (BR-54) makes the provider return the same charge, and invoice state guards repeated commands. Poison messages (unreadable, unknown type, unsupported version) go straight to dead-letter; others are retried up to five deliveries; the admin endpoint and `tools/dead-letters.ps1` replay them. The shared library is `Faro.Messaging` using `Azure.Messaging.ServiceBus` directly, with an in-memory transport of the same contract for tests and the emulator for the real-broker tests.
**ES:** **Outbox**: el mensaje es una fila de `Outbox` escrita en la misma transacción que el cambio de estado; `OutboxPublisher` lo envía y lo marca enviado (una caída tras enviar lo repite: está bien, ver inbox). **Inbox**: cada consumidor guarda el `MessageId` procesado en la misma transacción que su efecto y salta los repetidos. Debajo, **operaciones idempotentes**: la clave de pago (BR-54) hace que el proveedor devuelva el mismo cobro, y el estado de la factura protege de comandos repetidos. Los mensajes venenosos (ilegibles, tipo desconocido, versión no soportada) van directo a dead-letter; el resto se reintenta hasta cinco entregas; el endpoint de administración y `tools/dead-letters.ps1` los reprocesan. La biblioteca compartida es `Faro.Messaging` sobre `Azure.Messaging.ServiceBus` directo, con un transporte en memoria del mismo contrato para pruebas y el emulador para las pruebas con broker real.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| MassTransit / Wolverine / NServiceBus | MassTransit v9 and NServiceBus are commercial; Wolverine would hide the mechanics this step teaches. / MassTransit v9 y NServiceBus son comerciales; Wolverine escondería la mecánica que enseña este paso. |
| Service Bus duplicate detection only / Solo detección de duplicados de Service Bus | Covers sending twice, not the crash between save and send, nor a consumer effect repeated. / Cubre enviar dos veces, no la caída entre guardar y enviar, ni un efecto repetido en el consumidor. |
| Topics and subscriptions / Tópicos y suscripciones | Two point-to-point flows; queues are enough (roadmap: queues, not topics). Topics get a lab in `dotnet-labs`. / Son dos flujos punto a punto; alcanzan colas (roadmap: colas, no tópicos). Los tópicos tienen su lab en `dotnet-labs`. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** Message volume where polling the outbox hurts (then change-data-capture or a lower poll cost), or the need for ordering per booking (then sessions).
**ES:** Un volumen de mensajes donde sondear el outbox duela (entonces captura de cambios o menor costo de sondeo), o necesitar orden por reserva (entonces sesiones).

## Best argument against / Mejor argumento en contra

**EN:** "You rebuilt half of MassTransit." Answer: the outbox, inbox and dead-letter replay are a small library (`Faro.Messaging`) and the learning is the point; a production team would likely buy the library (ADR-009 records the licence reason).
**ES:** «Reescribiste media MassTransit». Respuesta: el outbox, el inbox y el reproceso son una biblioteca chica (`Faro.Messaging`) y el aprendizaje es el objetivo; un equipo en producción probablemente compraría la biblioteca (el ADR deja la razón de licencia).

## Consequences / Consecuencias

**EN:** Evidence: `PaymentSagaTests` (kill the Billing consumer after the charge ends in one charge, with the same crash and no key giving two), `ReliabilityTests` (dead-letter and replay) and `RealBrokerTests` (same guarantees on the emulator, opt-in).
**ES:** Evidencia: `PaymentSagaTests` (matar al consumidor tras cobrar termina en un cobro; la misma caída sin clave da dos), `ReliabilityTests` (dead-letter y reproceso) y `RealBrokerTests` (mismas garantías en el emulador, opt-in).
