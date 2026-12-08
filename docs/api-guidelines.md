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
    H --> S[FaroService scoped]
    S --> D[BookingScheduler<br/>domain rules BR-xx]
    D --> ST[FaroStore singleton<br/>under lock]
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
| Lifetimes / Ciclos de vida | Singleton: `FaroStore`, `BookingScheduler`, `TimeProvider`. Scoped: `FaroService`. Hosted service opens a scope per tick. | A singleton must never hold a scoped service. / Un singleton nunca guarda un servicio scoped. |
| Concurrency / Concurrencia | Every read-modify-write holds `FaroStore.Gate`. | No double booking (BR-06) until step 6 moves it to the database. / Sin doble reserva (BR-06) hasta que el paso 6 lo lleve a la base. |
| Options | `RateLimiting` and `Expiration` sections, validated at startup. | Fails fast on bad config. / Falla rápido con configuración mala. |
| Logging | JSON console, `LoggerMessage` source generator, never personal data. | Machine readable; cheap when disabled. / Legible por máquinas; barato si está apagado. |
| Rate limit | Fixed window per client IP, 429 + `Retry-After`. | Protects the API; per tenant limits come with identity (step 10). / Protege la API; límites por tenant llegan con identidad (paso 10). |
| Idempotency / Idempotencia | `POST .../bookings` accepts `Idempotency-Key`: same key and body replays the first answer (`Idempotency-Replayed: true`); same key with another body is 422. | A retried POST after a timeout must not book twice. / Un POST reintentado tras un timeout no debe reservar dos veces. |
| Pagination / Paginación | `page` (from 1) and `pageSize` (1 to 100, default 20); answer `{ items, page, pageSize, total }`. | Bounded responses. / Respuestas acotadas. |
| Background / Segundo plano | `PendingBookingSweeper` expires Pending bookings after 15 min (BR-09). | The rule needs someone to apply it when nobody calls. / La regla necesita que alguien la aplique cuando nadie llama. |

## Status codes / Códigos de estado

**EN:** Approved by Patricio on 2026-12-08 (domain note 17): standing rule. **ES:** Aprobado por Patricio el 2026-12-08 (nota 17 de dominio): regla vigente.

| Code | When / Cuándo |
|---|---|
| 200 / 201 | OK / created with `Location`. |
| 400 | Malformed body, failed validation, bad query. / Cuerpo mal formado, validación o query inválida. |
| 401 | Not authenticated. Not used yet (step 10). / Sin autenticar. Todavía no se usa (paso 10). |
| 403 | Authenticated but not allowed: `TenantSuspended`, `MemberBlocked`, `CrossTenantOperation`. / Autenticado pero no permitido. |
| 404 | Resource does not exist in this tenant (`NotFound`, `SpaceNotFound`, `LocationNotFound`). |
| 409 | Valid request, but it clashes with the current state: `SpaceNotAvailable`, `MemberHasOverlappingBooking`, `SpaceUnderMaintenance`, `InvalidStateTransition`, `BookingExpired`, check-in window errors. / Pedido válido que choca con el estado actual. |
| 422 | Well formed, but breaks a business rule of the request itself: duration, opening hours, lead time, capacity, idempotency key reuse. / Bien formado pero rompe una regla del pedido mismo. |
| 429 | Rate limit exceeded. |
| 500 | Bug; the body never carries internal detail. / Bug; el cuerpo no lleva detalle interno. |

**EN:** Rule of thumb: 400 = cannot parse or validate the shape; 422 = shape is fine, the content is not acceptable; 409 = the content would be fine in another moment or state.
**ES:** Regla práctica: 400 = no se puede leer o validar la forma; 422 = la forma está bien, el contenido no es aceptable; 409 = el contenido estaría bien en otro momento o estado.

## Known limits / Límites conocidos

**EN:** In-memory data (lost on restart), no authentication (step 10), no pricing (step 3 is not part of this API yet), output caching, gRPC and GraphQL not built: see `private/GAPS.md`.
**ES:** Datos en memoria (se pierden al reiniciar), sin autenticación (paso 10), sin precios (el paso 3 todavía no está en esta API), output caching, gRPC y GraphQL sin construir: ver `private/GAPS.md`.
