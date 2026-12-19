# API guidelines / Convenciones de la API

Status: current

**EN:** Conventions of the Faro REST API (v0.5, roadmap step 5), each with its why. Code: `src/Faro.Api`. Hand-test file: `src/Faro.Api/faro.http`.
**ES:** Convenciones de la API REST de Faro (v0.5, paso 5 del roadmap), cada una con su porqué. Código: `src/Faro.Api`. Archivo para probar a mano: `src/Faro.Api/faro.http`.

## Request journey / Recorrido de una request

```mermaid
flowchart LR
    C[Client] --> K[Kestrel]
    K --> EX[UseExceptionHandler<br/>errors to Problem Details]
    EX --> SC[UseStatusCodePages<br/>empty 4xx to Problem Details]
    SC --> RL[UseRateLimiter<br/>429 when over the limit]
    RL --> RT[Routing<br/>api/v1/tenants/...]
    RT --> VB[Model binding +<br/>validation: 400]
    VB --> H[Endpoint handler]
    H --> S[Mediator request<br/>handler in a module]
    S --> D[BookingScheduler<br/>domain rules BR-xx]
    D --> ST[FaroDbContext scoped<br/>SQL Server]
```

**EN:** Order matters: the error handler is first so it wraps everything after it; the rate limiter comes before routing work so rejected calls cost almost nothing. A request that fails validation never reaches the handler. A domain rule broken inside the handler throws `DomainException`, which the error handler turns into a Problem Details response.
**ES:** El orden importa: el manejador de errores va primero para envolver todo lo que sigue; el limitador va antes del trabajo de ruteo para que lo rechazado cueste casi nada. Una request que falla la validación nunca llega al handler. Una regla de dominio rota dentro del handler lanza `DomainException`, que el manejador de errores convierte en Problem Details.

## Conventions / Convenciones

| Topic / Tema | Rule / Regla | Why / Porqué |
|---|---|---|
| Style / Estilo | Minimal APIs, one file of endpoints grouped under `/api/v1/tenants`. | Little ceremony; the group shares version and rate limit. / Poca ceremonia; el grupo comparte versión y límite. |
| Tenant | Always in the path: `/tenants/{tenantId}/...`. A member or booking of another tenant answers 404. | Explicit isolation (BR-40); 404 does not reveal that the id exists elsewhere. / Aislamiento explícito (BR-40); 404 no revela que el id existe en otro tenant. |
| Version / Versión | URL segment `v1` (Asp.Versioning). A missing or unknown version is not routed. | Visible in logs and `.http` files; easy to cache. / Visible en logs y `.http`; fácil de cachear. |
| Ids | Random GUID (BR-41). | No sequence leaks. / No filtra secuencia. |
| JSON | camelCase, enums as strings, UTC instants with offset. | Readable and stable; OD-01. / Legible y estable; OD-01. |
| DTOs | Records in `Contracts/`; domain types never leave the API. | The contract can change without touching the domain. / El contrato cambia sin tocar el dominio. |
| Validation / Validación | DataAnnotations on DTOs (`AddValidation`) answer 400 with an `errors` map. DTOs must be `public`: the validation generator skips `internal` types. | Shape errors never reach domain code. / Los errores de forma no llegan al dominio. |
| Errors / Errores | Always `application/problem+json` (RFC 9457) with `type` (`urn:faro:problem:*`), `code`, `rule`, `traceId`. | One shape for clients; `code` is stable (UC-12). / Una forma para los clientes; `code` es estable (UC-12). |
| Lifetimes / Ciclos de vida | Singleton: `BookingScheduler`, `TimeProvider`, availability cache. Scoped: mediator handlers (v0.8 MediatR, own `Faro.Mediation` since v0.29; replaced `FaroService`), `FaroDbContext`. Hosted service opens a scope per tick. | A singleton must never hold a scoped service. / Un singleton nunca guarda un servicio scoped. |
| Concurrency / Concurrencia | Create and confirm run in a SERIALIZABLE transaction with an update lock on the space row. | No double booking (BR-06), see ADR-002. / Sin doble reserva (BR-06), ver ADR-002. |
| Options | `RateLimiting` and `Expiration` sections, validated at startup. | Fails fast on bad config. / Falla rápido con configuración mala. |
| Logging | JSON console, `LoggerMessage` source generator, never personal data. | Machine readable; cheap when disabled. / Legible por máquinas; barato si está apagado. |
| Rate limit | Fixed window per token subject (per IP and a lower limit when anonymous), 429 + `Retry-After` (step 10). | Protects the API; one noisy client does not slow the others. / Protege la API; un cliente ruidoso no frena a los demás. |
| Idempotency / Idempotencia | `POST .../bookings` accepts `Idempotency-Key`: same key and body replays the first answer (`Idempotency-Replayed: true`); same key with another body is 422; the key must be 1 to 200 visible ASCII characters, once (else 400, UC-219). | A retried POST after a timeout must not book twice. / Un POST reintentado tras un timeout no debe reservar dos veces. |
| Catalog / Catálogo (UC-10) | `PUT` edits name, capacity, rate, attributes (spaces) or name, address, hours (locations); `DELETE` is a logical delete (`Inactive`, 204): the item leaves default listings (`includeInactive=true` brings it back), takes no new bookings (409 `SpaceInactive` / `LocationInactive`) and keeps its existing bookings. Space type and location time zone never change. | History and bookings stay valid; the time zone anchors every booking. / El historial y las reservas siguen válidos; la zona horaria ancla toda reserva. |
| Availability / Disponibilidad (UC-11) | `GET .../availability?date=&durationMinutes=&spaceId=` or `&type=` (exactly one). 30-minute start grid, local date of the location, answers in the location offset, sorted by start. Applies BR-01 to BR-07; not the member rules (BR-08, BR-10). | One predictable grid for clients (BR-02). / Una grilla predecible para los clientes (BR-02). |
| Filters / Filtros | Spaces: `type`, `minCapacity`, `includeInactive`. Bookings (UC-14): `memberId`, `status`, `from` and `to` (on the start of the booking: `from` included, `to` excluded). | Simple and combinable; `from`/`to` mean "starts in this window". / Simples y combinables; `from`/`to` significan "empieza en esta ventana". |
| Correlation / Correlación | `X-Correlation-Id` is accepted (letters, digits, `-`, `_`, `.`, up to 64) or generated, echoed in the response, added to Problem Details (`correlationId`) and to the logging scope with `TenantId`. | Follow one request across log lines; the id never carries free text. / Seguir una request entre líneas de log; el id no lleva texto libre. |
| Refund / Reembolso | `POST .../bookings/{id}/cancel` stores `refund` (rate, amount, rule, explanation); `GET .../refund-preview` quotes without cancelling; `GET/PUT .../cancellation-policy` reads and sets the tenant tiers; `POST .../members/{id}/unblock` lifts a no-show block with a reason. `initiator`/`operatorReason` in the cancel body until step 10. | The client shows the refund before and after cancelling. / El cliente muestra el reembolso antes y después de cancelar. |
| Price / Precio | Every booking carries `price` with one line per step (`Base`, `PeakSurcharge`, `IncludedHours`, `Discount`, `Vat`, `Rounding`) that add up exactly to `total`; `netAmount` is the price without VAT. Plans (`/plans`), promo codes (`/promo-codes`) and `planId` on members feed it. Design: `docs/design-notes.md`. | Clients show the breakdown without recalculating anything. / Los clientes muestran el desglose sin recalcular nada. |
| Pagination / Paginación | `page` (from 1) and `pageSize` (1 to 100, default 20); answer `{ items, page, pageSize, total }`. | Bounded responses. / Respuestas acotadas. |
| Cursor / Cursor (UC-218, ADR-030) | `GET .../bookings/feed?limit=&cursor=` (limit 1 to 100, default 20), same filters as the list; answer `{ items, nextCursor }`, `nextCursor` null at the end, no total. Ordered by start, then id. The cursor is opaque: a forged one is 400. | A deep slice costs the same as the first and a new booking never shifts the next slice. A separate URL because the answer has another shape. / Una porción profunda cuesta lo mismo y una reserva nueva no corre la siguiente; URL aparte porque la respuesta tiene otra forma. |
| Output cache / Caché de salida (UC-220) | `GET` of locations, spaces, plans and cancellation policy are cached 60 s (Redis, or memory without Redis). Key = tenant + query + staff-or-member; only 200s; every catalog write evicts that tenant. Availability and bookings are not cached here. | Stable reads leave SQL alone; the policy runs after authorization. / Las lecturas estables no tocan SQL; la política corre después de autorizar. |
| Endpoint filters / Filtros de endpoint (UC-219) | `IdempotencyKeyFilter` on `POST .../bookings`; `EvictCatalogFilter` on catalog writes. Minimal APIs have no MVC filters: a filter wraps one endpoint or a group. | Cross-cutting rules written once, before the handler. / Reglas transversales escritas una vez, antes del manejador. |
| Background / Segundo plano | `OverdueSweepJob` (Hangfire, step 25, ADR-024; replaces `PendingBookingSweeper`) expires Pending bookings after 15 min (BR-09) and marks No-show the Confirmed ones 30 min after the start without check-in (BR-11), counting it on the member. | The rule needs someone to apply it when nobody calls. / La regla necesita que alguien la aplique cuando nadie llama. |

## Status codes / Códigos de estado

**EN:** Approved by Patricio on 2026-12-08 (domain note 17): standing rule. **ES:** Aprobado por Patricio el 2026-12-08 (nota 17 de dominio): regla vigente.

| Code | When / Cuándo |
|---|---|
| 200 / 201 | OK / created with `Location`. |
| 400 | Malformed body, failed validation, bad query (for example `to` before `from`, or availability without exactly one of `spaceId`/`type`). / Cuerpo mal formado, validación o query inválida. |
| 401 | No token or an invalid one (expired, wrong audience/issuer/signature), with `WWW-Authenticate: Bearer` (step 10). / Sin token o inválido, con `WWW-Authenticate: Bearer` (paso 10). |
| 403 | Authenticated but not allowed: role too low, route tenant differs from the token tenant (step 10), `TenantSuspended`, `MemberBlocked`, `CrossTenantOperation`. / Autenticado pero no permitido. |
| 404 | Resource does not exist in this tenant (`NotFound`, `SpaceNotFound`, `LocationNotFound`). |
| 409 | Valid request, but it clashes with the current state: `SpaceNotAvailable`, `MemberHasOverlappingBooking`, `SpaceUnderMaintenance`, `SpaceInactive`, `LocationInactive`, `InvalidStateTransition`, `BookingExpired`, check-in window errors. / Pedido válido que choca con el estado actual. |
| 422 | Well formed, but breaks a business rule of the request itself: duration, opening hours, lead time, capacity, idempotency key reuse, `InvalidRelocationTarget` (BR-57: the target space is not of the same type and location or lacks capacity). / Bien formado pero rompe una regla del pedido mismo. |
| 429 | Rate limit exceeded. |
| 500 | Bug; the body never carries internal detail. / Bug; el cuerpo no lleva detalle interno. |

**EN:** Rule of thumb: 400 = cannot parse or validate the shape; 422 = shape is fine, the content is not acceptable; 409 = the content would be fine in another moment or state.
**ES:** Regla práctica: 400 = no se puede leer o validar la forma; 422 = la forma está bien, el contenido no es aceptable; 409 = el contenido estaría bien en otro momento o estado.

## Known limits / Límites conocidos

**EN:** Data in SQL Server (step 6), no authentication (step 10); gRPC, GraphQL and Mapperly live in the lab `dotnet-labs/step-5-apis`, not in Faro (ADR-030). NFR-01 (availability p95 under 300 ms) is checked by a test on SQL Server data with 40 spaces, not on a real database.
**ES:** Datos en SQL Server (paso 6), sin autenticación (paso 10); gRPC, GraphQL y Mapperly viven en el lab `dotnet-labs/step-5-apis`, no en Faro (ADR-030).
