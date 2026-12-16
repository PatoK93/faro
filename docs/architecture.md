# Faro architecture (C4 and context map) / Arquitectura de Faro (C4 y mapa de contextos)

Status: current

**EN:** Diagrams updated for step 9 (v0.9): Billing is now its own service. Decisions and discarded alternatives: ADR-003 to ADR-010. Mermaid renders on GitHub.
**ES:** Diagramas actualizados al paso 9 (v0.9): Facturación ahora es un servicio aparte. Decisiones y alternativas descartadas: ADR-003 a ADR-010. Mermaid se ve en GitHub.

## 1. Context (C4 level 1) / Contexto (C4 nivel 1)

```mermaid
flowchart LR
    member["Member / Miembro<br/>books, cancels, sees invoices"]
    staff["Tenant staff / Personal del tenant<br/>catalog, check-in, refunds"]
    faro["Faro<br/>multi-tenant coworking SaaS"]
    sql[("SQL Server")]
    redis[("Redis<br/>availability cache")]
    bus["Azure Service Bus<br/>(emulator in dev)"]
    pay["Payment provider<br/>(simulated, BR-53)"]
    member --> faro
    staff --> faro
    faro --> sql
    faro --> redis
    faro --> bus
    faro --> pay
```

**EN:** The payment provider is simulated inside Billing (no real call leaves the machine). Email and fiscal integrations are still not called.
**ES:** El proveedor de pagos se simula dentro de Facturación (ninguna llamada real sale de la máquina). Email e integraciones fiscales todavía no se llaman.

## 2. Containers (C4 level 2) / Contenedores (C4 nivel 2)

```mermaid
flowchart LR
    web["Faro.Web<br/>Angular 22 SPA<br/>generated NSwag client"]
    api["Faro.Api<br/>ASP.NET Core<br/>modular monolith:<br/>Tenants, Bookings, Notifications"]
    billing["Faro.Billing.Service<br/>ASP.NET Core worker + HTTP<br/>invoices, payments (ADR-007)"]
    sql[("SQL Server FaroDb<br/>schemas: tenants, bookings,<br/>notifications, outbox/inbox")]
    sqlb[("SQL Server FaroBilling<br/>invoices, attempts,<br/>outbox/inbox")]
    redis[("Redis<br/>availability, TTL 30 s")]
    bus{{"Service Bus queues<br/>billing.commands<br/>bookings.replies"}}
    web -- "HTTPS /api/v1 (OpenAPI)" --> api
    api -- "EF Core" --> sql
    api -- "cache-aside" --> redis
    api -- "outbox → ChargeBookingRequested,<br/>VoidInvoiceRequested" --> bus
    bus -- "BookingPayment*, InvoiceVoided<br/>(inbox, idempotent)" --> api
    bus --> billing
    billing -- "replies via outbox" --> bus
    billing -- "EF Core" --> sqlb
    api -- "HTTP GET invoice<br/>timeout, retry, breaker" --> billing
```

## 3. Components (C4 level 3): modules / Componentes: módulos

**EN:** `Faro.Billing` is hosted by `Faro.Billing.Service`, not by `Faro.Api` (the API does not reference it, NFR-23). The diagram shows the libraries; the host line for Billing is the service.
**ES:** `Faro.Billing` lo aloja `Faro.Billing.Service`, no `Faro.Api` (la API no la referencia, NFR-23). El diagrama muestra las bibliotecas; la línea del anfitrión de Facturación es el servicio.

```mermaid
flowchart TB
    host["Faro.Api (host)<br/>endpoints, EF mapping, migrations, wiring"]
    subgraph modules["Modules / Módulos"]
        tenants["Faro.Tenants<br/>Domain + Application"]
        bookings["Faro.Bookings<br/>Domain + Application"]
        billing["Faro.Billing<br/>Domain + Application"]
        notif["Faro.Notifications<br/>Domain + Application"]
    end
    contracts["Faro.Bookings.Contracts<br/>BookingConfirmed, BookingCancelled"]
    bcontracts["Faro.Billing.Contracts<br/>messages and queue names"]
    messaging["Faro.Messaging<br/>outbox, inbox, transports,<br/>dead-letter admin"]
    kernel["Faro.SharedKernel<br/>ids, TimeInterval, DomainException"]
    host --> tenants
    host --> bookings
    host --> notif
    host --> messaging
    host --> bcontracts
    bookings --> tenants
    bookings --> contracts
    bookings --> bcontracts
    bookings --> messaging
    billing --> bcontracts
    billing --> messaging
    billing --> contracts
    notif --> contracts
    tenants --> kernel
    bookings --> kernel
    billing --> kernel
    notif --> kernel
```

**EN:** Arrows are the only allowed references (checked by `Faro.Architecture.Tests`, UC-53). Inside a module the rule is the same: `Domain` depends on nothing, `Application` depends on `Domain`.
**ES:** Las flechas son las únicas referencias permitidas (las verifica `Faro.Architecture.Tests`, UC-53). Dentro de un módulo rige lo mismo: `Domain` no depende de nada, `Application` depende de `Domain`.

## 4. Context map (DDD) / Mapa de contextos

| Context / Contexto | Language it owns / Lenguaje que posee | Relation / Relación |
|---|---|---|
| Tenants | Tenant, Location, Space, Plan, PromoCode, Member, CancellationPolicy | Upstream of Bookings (customer/supplier: Bookings reads the catalog through Tenants' public types). / Aguas arriba de Reservas. |
| Bookings | Booking, price, refund, availability | Downstream of Tenants; publishes events (open host language: the contract project). / Aguas abajo de Tenants; publica eventos. |
| Billing | Invoice, payment attempt | Customer/supplier by messages (v0.9): it receives `ChargeBookingRequested`, replies with the outcome, never reads Bookings' data; anti-corruption by the contract project. / Cliente/proveedor por mensajes: recibe el pedido de cobro y responde el resultado, nunca lee datos de Reservas. |
| Notifications | NotificationRecord | Conformist to Bookings' events. / Conformista de los eventos de Reservas. |

**EN:** Tenants also publishes `SpaceChanged`; Bookings listens and drops cached availability (Tenants never calls Bookings).
**ES:** Tenants también publica `SpaceChanged`; Reservas escucha y descarta la disponibilidad cacheada (Tenants nunca llama a Reservas).

## 5. A request, end to end: confirm with payment (saga) / Un pedido de punta a punta: confirmar con pago (saga)

```mermaid
sequenceDiagram
    participant C as Client
    participant A as Faro.Api (Bookings)
    participant D as FaroDb
    participant Q as Service Bus
    participant B as Faro.Billing.Service
    participant P as Payment provider
    C->>A: POST /bookings/{id}/confirm
    A->>D: tx: check rules, AwaitingPayment, Outbox(ChargeBookingRequested)
    A-->>C: 202 Accepted
    A->>Q: OutboxPublisher sends billing.commands
    Q->>B: ChargeBookingRequested (at least once)
    B->>P: charge(amount, payment key)
    P-->>B: approved / declined / timeout
    B->>B: tx: invoice (number if paid), Inbox, Outbox(reply)
    B->>Q: bookings.replies
    Q->>A: BookingPaymentApproved | Rejected | TimedOut
    A->>D: tx: Inbox, Confirmed or Cancelled (+ BookingConfirmed for Notifications)
    C->>A: GET /bookings/{id} (polling, FE-08)
    A-->>C: status, paymentStatus, invoiceNumber
```

**EN:** If the consumer dies after the provider charged and before the invoice is saved, the message returns to the queue, the same payment key goes to the provider and the same charge comes back: one charge (UC-63). A late approval for a booking that can no longer be confirmed sends `VoidInvoiceRequested` (compensation).
**ES:** Si el consumidor muere después de que el proveedor cobró y antes de guardar la factura, el mensaje vuelve a la cola, la misma clave de pago llega al proveedor y vuelve el mismo cobro: un solo cobro (UC-63). Una aprobación tardía para una reserva que ya no se puede confirmar envía `VoidInvoiceRequested` (compensación).

## 6. Messaging transports / Transportes de mensajería (step 16, ADR-019)

**EN:** `IMessageTransport` has three implementations chosen by `Messaging:Transport`: Azure Service Bus (default; emulator in Compose, kind and CI), Amazon SQS (`Sqs`; Floci in `compose.aws.yaml`, real AWS never used) and in-memory (tests). Outbox, inbox, the payment saga and every handler are the same for all three; only the guarantees at the edge differ in mechanism (lock vs visibility timeout, sub-queue vs second `-dlq` queue). See `docs/azure-vs-aws.md`.
**ES:** `IMessageTransport` tiene tres implementaciones elegidas por `Messaging:Transport`: Service Bus (por defecto), SQS (`Sqs`, Floci en `compose.aws.yaml`) y en memoria. Outbox, inbox, la saga y los manejadores son los mismos; solo cambia el mecanismo en el borde.
