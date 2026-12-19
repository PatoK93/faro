# Queries, plans and the N+1 / deadlock cases / Consultas, planes y los casos N+1 y deadlock

Status: current

Step / Paso: 6 (v0.6) · UC-33 and UC-34 · ADR: `docs/adr/ADR-002-persistence-and-double-booking.md`

**EN:** Numbers measured on 2026-12-09 on SQL Server 2025 Developer (local), with `tools/sql/bench-seed.sql`: 1 tenant, 40 spaces, 200 members, **200,000 bookings over 3 years**. Reproduce with `tools/sql/bench-queries.sql` (`sqlcmd -I`, `SET STATISTICS IO, TIME ON`). "Reads" = logical reads on `Bookings`; fewer pages read is the stable measure (times at this size are a few ms and noisy).
**ES:** Números medidos el 2026-12-09 en SQL Server 2025 Developer (local), con `tools/sql/bench-seed.sql`: 1 tenant, 40 espacios, 200 miembros, **200.000 reservas en 3 años**. Se reproducen con `tools/sql/bench-queries.sql`. «Lecturas» = lecturas lógicas sobre `Bookings`; menos páginas leídas es la medida estable (los tiempos a este tamaño son de pocos ms y ruidosos).

## 1. The model that makes them possible / El modelo que las hace posibles

**EN:** Since v0.8 tables live in one SQL schema per module (`bookings.Bookings`, `tenants.Spaces`, …; ADR-003); the names below are the short ones. The price lives as JSON in `Bookings.Price`. Parsing JSON per row would make every report a scan, so two **persisted computed columns** expose what reports read: `PriceTotal` (`JSON_VALUE($.total)`) and `IncludedHours` (`$.includedHoursCovered`). They are stored once at write time and can be indexed.
**ES:** El precio vive como JSON en `Bookings.Price`. Parsear JSON por fila haría de cada informe un scan; por eso dos **columnas calculadas persistidas** exponen lo que leen los informes: `PriceTotal` e `IncludedHours`. Se guardan al escribir y se pueden indexar.

## 2. Indexes added after measuring / Índices agregados tras medir

Migration `AddReportIndexes`:

| Index | Definition | Why / Por qué |
|---|---|---|
| `IX_Bookings_Report` | `(TenantId, [Start]) INCLUDE (SpaceId, MemberId, Status, [End], PriceTotal, IncludedHours)` | Every report filters by tenant and a date range, then reads a few columns. The key makes it a range **seek**; `INCLUDE` makes it **covering** (no key lookup into the clustered index). / Todo informe filtra por tenant y rango de fechas y lee pocas columnas: el índice es un seek de rango y cubriente. |
| `IX_Bookings_NoShow` | `(TenantId, MemberId) WHERE Status = 'NoShow'` | Filtered index: only ~10% of rows are no-shows, so it is tiny. / Índice filtrado: solo ~10% son no-shows. |

**EN:** Cost: each index slows every INSERT/UPDATE of a booking a little and uses disk. The covering index is wide; it is justified because the reports are read far more than bookings change status, and booking writes already hold a lock on the space row (ADR-002). Existing indexes (`IX_Bookings_Space (SpaceId, Status)`, `IX_Bookings_Member (MemberId, Status)`) serve booking creation (overlap checks) and the FK lookups.
**ES:** Costo: cada índice enlentece un poco todo INSERT/UPDATE de reservas y ocupa disco. El cubriente es ancho; se justifica porque los informes se leen mucho más de lo que cambian las reservas.

## 3. The five queries, before and after / Las cinco consultas, antes y después

| # | Query / Consulta | Plan before / Plan antes | Reads before | Plan after / Plan después | Reads after |
|---|---|---|---|---|---|
| Q1 | Occupancy by location: booked hours per location in a month / ocupación por sede | Clustered index scan of all `Bookings` (parallel), hash joins | 10,603 | Seek `IX_Bookings_Report` (range), join to `Spaces`/`Locations` | **96** |
| Q2 | Revenue by month: `SUM(PriceTotal)` of Completed, one year / ingresos por mes | Clustered index scan | 10,603 | Seek `IX_Bookings_Report` (range of the year) + stream aggregate | **1,100** |
| Q3 | No-shows by member, top 10 / no-shows por miembro | Scan of a whole nonclustered index (`IX_Bookings_Status`), key lookups | 3,663 | Scan of the tiny filtered `IX_Bookings_NoShow` | **137** |
| Q4 | Most used spaces, top 10, 4 months / espacios más usados | Clustered index scan | 10,603 | Seek `IX_Bookings_Report` (range) | **370** |
| Q5 | Included hours consumed per member, top 10, one month / horas incluidas consumidas | Clustered index scan | 10,603 | Seek `IX_Bookings_Report` (range), covering | **96** |

**EN:** Reading a plan: look for the operator that touches `Bookings` (scan vs seek), the estimated vs actual rows, and the lookups. Before, every query reads the table (or a whole index); after, each reads only the pages of its date range. Q2 reads more than the others because it covers a whole year (about a third of the table), not a month; the index still cuts reads about 10x. Elapsed time stayed in single-digit/low-tens of ms both times (cache is warm); **do not claim a time win at this size, claim the reads**. With the production-sized table the page count is what grows.
**ES:** Leer un plan: mirar el operador que toca `Bookings` (scan o seek), filas estimadas vs reales y los lookups. Antes cada consulta lee la tabla (o un índice entero); después cada una lee solo las páginas de su rango de fechas. Q2 lee más porque abarca un año (un tercio de la tabla), no un mes; igual baja unas 10 veces. El tiempo se mantuvo en pocos ms: **a este tamaño se defiende la cantidad de lecturas, no el tiempo**.

**AI rule / Regla con IA:** the candidate indexes were proposed, then **validated here with the real plan and the numbers above** before keeping them. / los índices candidatos se propusieron y se validaron acá con el plan real y estos números.

## 4. Tenant isolation in queries / Aislamiento por tenant en las consultas

**EN:** Application queries never write `WHERE TenantId = ...` by hand: a global query filter adds it (UC-31). The report SQL above is run by an operator (sqlcmd), so it carries the filter explicitly. In the API, `FaroDbContext.UseTenant` sets the tenant; with none set the filter returns nothing.
**ES:** Las consultas de la aplicación no escriben `WHERE TenantId = ...` a mano: lo agrega un filtro global (UC-31). El SQL de informes lo corre una persona con sqlcmd, así que lleva el filtro explícito.

## 5. N+1 (UC-34)

**EN:** *Reproduce:* list bookings and read each member's name with a query inside the loop → 1 query for the list + 1 per booking (6 queries for 5 bookings; 101 for 100). *Fix:* one join/projection → 1 query. Test: `ConcurrencyTests.N_plus_one_is_reproduced_with_a_loop_and_fixed_with_one_projection` counts the commands EF sends. In the service the same idea shows up as `Include(...).AsSplitQuery()` for the tenant catalog (5 queries total, not one per space) and `AsNoTracking` for lists.
**ES:** *Reproducir:* listar reservas y leer el nombre de cada miembro con una consulta dentro del bucle → 1 consulta + 1 por reserva. *Arreglo:* un join/proyección → 1 consulta. La prueba cuenta los comandos que manda EF.

## 6. Isolation levels and what each one prevents / Niveles de aislamiento

| Level | Dirty read | Non-repeatable read | Phantom |
|---|---|---|---|
| READ UNCOMMITTED | possible | possible | possible |
| READ COMMITTED (SQL Server default) | prevented | possible | possible |
| REPEATABLE READ | prevented | prevented | possible |
| SERIALIZABLE | prevented | prevented | prevented (range locks) |
| SNAPSHOT | prevented | prevented | prevented (row versions, no read locks) |

**EN:** "No double booking" is a **phantom** problem: two transactions each read "no booking in this range" and each inserts. Only SERIALIZABLE (or a lock that makes them take turns) stops it. Faro uses both: SERIALIZABLE plus `UPDLOCK, HOLDLOCK` on the space row (ADR-002).
**ES:** «Sin doble reserva» es un problema de **fantasmas**: dos transacciones leen «no hay reserva en este rango» y ambas insertan. Solo SERIALIZABLE (o un bloqueo que las haga esperar turno) lo evita.

## 7. Deadlock (UC-34)

**EN:** *Reproduce:* transaction A updates space 1 then space 2; transaction B updates space 2 then space 1; each holds what the other wants → SQL Server picks a victim and fails it with **error 1205**. *Fix:* take locks in one fixed order (`FaroService.LockAsync`: space, then member, always) so nobody waits in a cycle; and retry a victim up to 3 times, because a 1205 transaction is rolled back whole and safe to repeat. Test: `ConcurrencyTests.Deadlock_is_reproduced_with_opposite_lock_order_and_fixed_with_a_fixed_order`.
**ES:** *Reproducir:* A actualiza el espacio 1 y luego el 2; B el 2 y luego el 1; cada una retiene lo que la otra quiere → SQL Server elige una víctima y la falla con **error 1205**. *Arreglo:* tomar los bloqueos siempre en el mismo orden y reintentar a la víctima hasta 3 veces (su transacción se revirtió entera).

## 8. Redis cache / Caché Redis (UC-32)

**EN:** Cache-aside for availability: read Redis; on a miss compute from the database and store with a 30 s TTL (NFR-02). Key `faro:avail:{tenant}:{space}:v{version}:{date}:{duration}`. Any create / confirm / cancel / expire / no-show / space edit increments `faro:avail:ver:{tenant}:{space}`, so every cached day of that space becomes unreachable at once. Creating or confirming a booking never reads the cache. When to invalidate: on every change that alters free slots; when **not** to cache: anything that decides a booking. Redis down = cache miss, the request still works.
**ES:** Cache-aside de la disponibilidad: se lee Redis; en un miss se calcula desde la base y se guarda con TTL de 30 s (NFR-02). Cualquier alta, confirmación, cancelación, vencimiento, no-show o edición del espacio sube la versión del espacio y todos sus días cacheados quedan inalcanzables. Crear o confirmar nunca lee la caché. Redis caído = miss: el pedido igual funciona.

## 9. Row-level security and slow commands / Seguridad por fila y comandos lentos (gaps step 6, UC-222, UC-223)

**EN:** Since v0.28 SQL Server itself hides other tenants' rows: a security policy reads `SESSION_CONTEXT('TenantId')`, which `TenantSessionInterceptor` sets before every EF command (ADR-033). Consequence for this document: the report SQL above, run with sqlcmd, needs `EXEC sp_set_session_context N'CrossTenant', 1;` first (the `tools/sql` scripts have it) or it returns no rows. The plans and reads in section 3 do not change: the predicate is an inline function, so the optimizer folds it into the query; the extra cost is a second filter on `TenantId`, already the first column of the report indexes. Commands slower than `Database:SlowCommandMs` (500 ms) are logged as warnings with the first SQL line, so a slow query shows up before anyone asks for a plan.
**ES:** Desde v0.28 SQL Server mismo oculta las filas de otros tenants: una política de seguridad lee `SESSION_CONTEXT('TenantId')`, que `TenantSessionInterceptor` fija antes de cada comando de EF (ADR-033). Consecuencia para este documento: el SQL de informes de arriba, corrido con sqlcmd, necesita antes `EXEC sp_set_session_context N'CrossTenant', 1;` (los scripts de `tools/sql` ya lo tienen) o no devuelve filas. Los planes y lecturas de la sección 3 no cambian: el predicado es una función en línea que el optimizador integra a la consulta. Los comandos más lentos que `Database:SlowCommandMs` (500 ms) quedan en el log como advertencia con la primera línea del SQL.

