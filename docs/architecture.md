# Faro architecture (C4 and context map) / Arquitectura de Faro (C4 y mapa de contextos)

Status: current

**EN:** Diagrams for step 8 (v0.8). Decisions and discarded alternatives: ADR-003 to ADR-006. Mermaid renders on GitHub.
**ES:** Diagramas del paso 8 (v0.8). Decisiones y alternativas descartadas: ADR-003 a ADR-006. Mermaid se ve en GitHub.

## 1. Context (C4 level 1) / Contexto (C4 nivel 1)

```mermaid
flowchart LR
    member["Member / Miembro<br/>books, cancels, sees invoices"]
    staff["Tenant staff / Personal del tenant<br/>catalog, check-in, refunds"]
    faro["Faro<br/>multi-tenant coworking SaaS"]
    sql[("SQL Server")]
    redis[("Redis<br/>availability cache")]
    member --> faro
    staff --> faro
    faro --> sql
    faro --> redis
```

**EN:** No external system is called yet (payments, email and fiscal integrations arrive from v0.9).
**ES:** Todavía no se llama a ningún sistema externo (pagos, email e integraciones fiscales llegan desde v0.9).

## 2. Containers (C4 level 2) / Contenedores (C4 nivel 2)

```mermaid
flowchart LR
    web["Faro.Web<br/>Angular 22 SPA<br/>generated NSwag client"]
    api["Faro.Api<br/>ASP.NET Core, one deployable<br/>modular monolith"]
    sql[("SQL Server<br/>schemas: tenants, bookings,<br/>billing, notifications")]
    redis[("Redis<br/>availability, TTL 30 s")]
    web -- "HTTPS /api/v1 (OpenAPI)" --> api
    api -- "EF Core" --> sql
    api -- "cache-aside" --> redis
```

## 3. Components (C4 level 3): modules of Faro.Api / Componentes: módulos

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
    kernel["Faro.SharedKernel<br/>ids, TimeInterval, DomainException"]
    host --> tenants
    host --> bookings
    host --> billing
    host --> notif
    bookings --> tenants
    bookings --> contracts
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
| Billing | Invoice (draft) | Conformist to Bookings' events: it copies the ids and the total, never reads Bookings. / Conformista de los eventos de Reservas. |
| Notifications | NotificationRecord | Conformist to Bookings' events. / Conformista de los eventos de Reservas. |

**EN:** Tenants also publishes `SpaceChanged`; Bookings listens and drops cached availability (Tenants never calls Bookings).
**ES:** Tenants también publica `SpaceChanged`; Reservas escucha y descarta la disponibilidad cacheada (Tenants nunca llama a Reservas).

## 5. A request, end to end / Un pedido de punta a punta

```mermaid
sequenceDiagram
    participant C as Client
    participant E as Endpoint (Faro.Api)
    participant H as ConfirmBookingHandler (Bookings)
    participant D as SQL Server
    participant B as CreateDraftInvoice (Billing)
    participant N as RecordNotifications (Notifications)
    C->>E: POST /bookings/{id}/confirm
    E->>H: Send(ConfirmBookingCommand)
    H->>D: SERIALIZABLE tx, lock space, confirm, commit
    H-->>B: Publish(BookingConfirmed)
    B->>D: insert draft invoice (billing.Invoices)
    H-->>N: Publish(BookingConfirmed)
    N->>D: insert notice (notifications.Notifications)
    H-->>E: Booking
    E-->>C: 200 BookingResponse
```
