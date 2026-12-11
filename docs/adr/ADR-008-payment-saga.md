# ADR-008: Payment saga, orchestrated by Bookings / Saga de pago, orquestada por Reservas

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 9 (v0.9) · Spec: UC-61, UC-62

## Context / Contexto

**EN:** Confirming a booking now spans two services and a payment provider that can approve, reject, hang or lose its answer. There is no distributed transaction; we need a way to reach a consistent end state anyway.
**ES:** Confirmar una reserva ahora abarca dos servicios y un proveedor de pagos que puede aprobar, rechazar, colgarse o perder la respuesta. No hay transacción distribuida; igual hace falta llegar a un estado final consistente.

## Decision / Decisión

**EN:** An **orchestrated** saga whose state lives on the `Booking` (`PaymentStatus`, `PaymentKey`, `InvoiceNumber`). `ConfirmBooking` validates, sets AwaitingPayment and writes `ChargeBookingRequested` to the outbox in one transaction (HTTP 202). Billing charges and replies `BookingPaymentApproved`, `BookingPaymentRejected` or `BookingPaymentTimedOut`. Reply handlers move the booking to Confirmed or Cancelled and guard on `PaymentStatus == AwaitingPayment` so a duplicate reply changes nothing. Compensation: a late approval (booking cancelled or no longer confirmable) sends `VoidInvoiceRequested`, Billing refunds and replies `InvoiceVoided`. The provider call retries (up to three deliveries) before Billing gives up with a timeout reply.
**ES:** Una saga **orquestada** cuyo estado vive en la `Booking` (`PaymentStatus`, `PaymentKey`, `InvoiceNumber`). `ConfirmBooking` valida, pone AwaitingPayment y escribe `ChargeBookingRequested` en el outbox en una transacción (HTTP 202). Facturación cobra y responde `BookingPaymentApproved`, `BookingPaymentRejected` o `BookingPaymentTimedOut`. Los manejadores de respuesta pasan la reserva a Confirmada o Cancelada y se protegen con `PaymentStatus == AwaitingPayment` para que una respuesta repetida no cambie nada. Compensación: una aprobación tardía (reserva cancelada o ya no confirmable) envía `VoidInvoiceRequested`, Facturación devuelve el cobro y responde `InvoiceVoided`. La llamada al proveedor se reintenta (hasta tres entregas) antes de que Facturación se rinda con un timeout.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Choreography (each service reacts to events) / Coreografía | With two participants the flow is simple, but the end-to-end rule (who cancels the booking on a decline?) would be spread across services. / Con dos participantes el flujo es simple, pero la regla de punta a punta (¿quién cancela la reserva ante un rechazo?) quedaría repartida. |
| Two-phase commit / Commit en dos fases | No broker or provider supports it; blocks on failures. / Ningún broker ni proveedor lo soporta; se bloquea ante fallas. |
| Saga state in its own table or MassTransit state machine / Estado en tabla propia o máquina de estados de MassTransit | The aggregate already owns the lifecycle; MassTransit is commercial (ADR-009). / El agregado ya es dueño del ciclo de vida; MassTransit es comercial (ADR-009). |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** A third participant (stock, notifications that must not be lost, a second provider) or a flow with many branches: then a dedicated state machine or a workflow engine pays for itself.
**ES:** Un tercer participante (stock, avisos que no pueden perderse, un segundo proveedor) o un flujo con muchas ramas: ahí una máquina de estados dedicada o un motor de flujos se justifica.

## Best argument against / Mejor argumento en contra

**EN:** "Putting saga state on the aggregate pollutes the domain with infrastructure." Answer: the payment state is domain language (a booking awaiting payment is a business fact the user sees), and keeping it there makes the guard against duplicate replies a one-line check.
**ES:** «Poner el estado de la saga en el agregado contamina el dominio con infraestructura». Respuesta: el estado del pago es lenguaje del dominio (una reserva esperando pago es un hecho de negocio que ve el usuario), y tenerlo ahí vuelve la protección contra respuestas repetidas una verificación de una línea.

## Consequences / Consecuencias

**EN:** Behavior change recorded in BR-10: confirming no longer confirms at once. A booking can sit Pending while paying (the 15-minute expiry still applies). The front polls (FE-08).
**ES:** Cambio de comportamiento anotado en BR-10: confirmar ya no confirma al instante. Una reserva puede quedar Pendiente mientras se paga (el vencimiento de 15 minutos sigue). El front consulta a intervalos (FE-08).
