# Domain notes / Notas de dominio: assumptions and gaps in roadmap step 2 / supuestos y huecos del paso 2

Status: current

**EN:** The spec is silent or ambiguous on the points below. These are the choices made in code; confirm or change them and log it in the spec's decision log.

**ES:** La spec no dice nada o es ambigua en los puntos de abajo. Son las decisiones tomadas en el código; confirmarlas o cambiarlas y anotarlo en la bitácora de la spec.

| # | Topic / Tema | Choice in code / Decisión en el código | Rule / Regla |
|---|---|---|---|
| 1 | UC-01 mentions price on creation / UC-01 menciona precio al crear | Pricing not implemented yet; bookings are created without price. / Precios todavía no implementados; las reservas se crean sin precio. | BR-20 to BR-28 (next release / próximo release) |
| 2 | Start alignment / Alineación del inicio | Only the duration must be a multiple of 30 minutes; the start may be any minute. / Solo la duración debe ser múltiplo de 30 minutos; el inicio puede ser cualquier minuto. | BR-02 |
| 3 | Duration for dedicated desks and private offices / Duración de escritorios fijos y oficinas privadas | Same maximum as rooms and booths (8 h); no half/full-day restriction. / Mismo máximo que salas y cabinas (8 h); sin restricción de medio día/día completo. | BR-03 |
| 4 | Booking crossing local midnight / Reserva que cruza la medianoche local | Rejected as outside opening hours; hours cannot extend to 24:00. / Rechazada por fuera de horario; el horario no puede llegar a las 24:00. | BR-04 |
| 5 | Cleaning buffer / Buffer de limpieza | Applied after meeting rooms only, symmetric on both bookings compared. / Solo después de salas de reunión, simétrico en ambas reservas comparadas. | BR-06 |
| 6 | Pending booking after 15 min, before the job runs / Pendiente pasados 15 min, antes de que corra la tarea | No longer holds the space and cannot be confirmed; the job later marks it Expired. / Ya no retiene el espacio ni se puede confirmar; la tarea luego la marca Vencida. | BR-09 |
| 7 | Cancelling an expired-but-not-yet-marked Pending booking / Cancelar una Pendiente vencida pero aún no marcada | Allowed. / Permitido. | BR-09 |
| 8 | Attendees / Asistentes | Validated against capacity for meeting rooms only; at least 1 everywhere. / Se valida contra la capacidad solo en salas de reunión; mínimo 1 en todos. | BR-12 |
| 9 | Blocked member / Miembro bloqueado | Domain exposes `BlockedUntil` and rejects creation and confirmation; the blocking rule (3 no-shows in 30 days) comes with the cancellation release. / El dominio expone `BlockedUntil` y rechaza crear y confirmar; la regla que bloquea (3 no-shows en 30 días) llega con el release de cancelación. | BR-10, BR-31 |
| 10 | Relocation on maintenance / Reubicación por mantenimiento | Not implemented; defined in v0.8 of the spec. / No implementada; se define en v0.8 de la spec. | BR-07 |
| 11 | Cross-tenant access / Acceso entre tenants | Unknown space in the tenant: `SpaceNotFound`; member or booking of another tenant: `CrossTenantOperation`. / Espacio inexistente en el tenant: `SpaceNotFound`; miembro o reserva de otro tenant: `CrossTenantOperation`. | BR-40 |
| 12 | Tenant cancellation policy / Política de cancelación del tenant | Not modeled yet. / Todavía no modelada. | BR-30 to BR-34 |
| 13 | Suspended tenant or space in maintenance vs existing Pending bookings / Tenant suspendido o espacio en mantenimiento frente a reservas Pendientes existentes | `Confirm` also rejects (`TenantSuspended`, `SpaceUnderMaintenance`), not only creation. / `Confirm` también rechaza, no solo la creación. | BR-42, BR-07 |
| 14 | Flex desk with 2 h or 6 h / Puesto flexible con 2 h o 6 h | Rejected with `DurationExceedsMaximum`; the name also covers "not in the allowed set (4 h or 8 h)". Rename candidate. / Rechazado con `DurationExceedsMaximum`; el nombre cubre también "fuera del conjunto permitido (4 h u 8 h)". Candidato a renombrar. | BR-03 |
| 15 | Automatic No-show / No-show automático | Only manual `MarkNoShow` after the window closes; the automatic transition (background job) is not implemented yet. / Solo `MarkNoShow` manual al cerrar la ventana; la transición automática (tarea en segundo plano) todavía no está implementada. | BR-11 |
| 16 | Attendees below 1 / Asistentes menores a 1 | Throws `ArgumentOutOfRangeException` (invalid input), not a typed `DomainException`. Pending decision: type it. / Lanza `ArgumentOutOfRangeException` (entrada inválida), no una `DomainException` tipada. Decisión pendiente: tipar el error. | BR-12 |
| 17 | HTTP status of domain errors / Estado HTTP de los errores de dominio | 404 not found, 403 `TenantSuspended`/`MemberBlocked`/`CrossTenantOperation`, 409 state or availability clashes, 422 the rest. Full table in `docs/api-guidelines.md`. Decision of the API step, not in the spec. **Approved by Patricio on 2026-12-08: standing rule.** / 404 no existe, 403 suspendido/bloqueado/cross-tenant, 409 choques de estado o disponibilidad, 422 el resto. Tabla completa en `docs/api-guidelines.md`. Decisión del paso de API, no está en la spec. **Aprobada por Patricio el 2026-12-08: vigente como regla.** | UC-12 |
| 18 | Automatic expiry / Vencimiento automático | `PendingBookingSweeper` (API) expires Pending bookings every 30 s; automatic No-show (note 15) still not implemented. / `PendingBookingSweeper` (API) vence Pendientes cada 30 s; el No-show automático (nota 15) sigue sin implementar. | BR-09 |
