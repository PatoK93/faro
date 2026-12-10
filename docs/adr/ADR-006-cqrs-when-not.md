# ADR-006: CQRS in the code, not in the data / CQRS en el código, no en los datos

Status: current

Date / Fecha: 2026-12-10 · Step / Paso: 8 (v0.8)

## Context / Contexto

**EN:** The roadmap asks to know CQRS and when not to use it. Faro already separates reads from writes by request type (`...Command` and `...Query`).
**ES:** El roadmap pide conocer CQRS y cuándo no usarlo. Faro ya separa lecturas de escrituras por tipo de solicitud (`...Command` y `...Query`).

## Decision / Decisión

**EN:** Level 1 only: separate command and query requests and handlers, same model and same database. Queries use `AsNoTracking`; commands load aggregates and go through the domain. We do **not** build separate read models, a separate read database or event sourcing.
**ES:** Solo nivel 1: solicitudes y manejadores separados para comandos y consultas, mismo modelo y misma base. Las consultas usan `AsNoTracking`; los comandos cargan agregados y pasan por el dominio. **No** se arman modelos de lectura aparte, base de lectura aparte ni event sourcing.

## Alternatives discarded / Alternativas descartadas

| Option / Opción | Why not / Por qué no |
|---|---|
| Separate read model (denormalized tables or Redis views) / Modelo de lectura aparte | The only slow reads (reports, docs/queries.md) were fixed with indexes and computed columns; availability already has a cache (UC-32). / Las únicas lecturas lentas se arreglaron con índices y columnas calculadas; la disponibilidad ya tiene caché. |
| Event sourcing / Event sourcing | Needs a business reason to keep every change (audit, replay). Booking history is already a list of status changes. / Necesita una razón de negocio. El historial de la reserva ya es una lista de cambios de estado. |
| No separation (service methods) / Sin separación | Fine at small size; it stopped being fine at 30 use cases. / Bien en chico; dejó de serlo con 30 casos de uso. |

## What would change this decision / Qué dato cambiaría la decisión

**EN:** A report or screen whose read load or shape fights the write model (p95 above target with indexes and cache already tried), or an audit requirement that needs the full history of changes. Then add a read model for that one query, not for the whole system.
**ES:** Un informe o pantalla cuya carga o forma de lectura pelea con el modelo de escritura (p95 sobre el objetivo con índices y caché ya probados), o un requisito de auditoría que exija todo el historial. Entonces se agrega un modelo de lectura para esa consulta, no para todo el sistema.

## Best argument against / Mejor argumento en contra

**EN:** "Calling this CQRS is marketing: it is just naming conventions, and a `ListBookingsQuery` that returns domain entities which the endpoint then maps is not a read model." Answer: agreed; that is why this ADR says level 1 and does not claim more. The value is the seam: a query can later move to its own model without touching commands.
**ES:** «Llamar a esto CQRS es marketing: son convenciones de nombres, y una `ListBookingsQuery` que devuelve entidades de dominio que el endpoint mapea no es un modelo de lectura». Respuesta: de acuerdo; por eso este ADR dice nivel 1 y no promete más. El valor es la costura: una consulta puede pasar luego a su propio modelo sin tocar los comandos.
