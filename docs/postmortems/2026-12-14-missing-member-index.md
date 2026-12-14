# Postmortem: create-booking p95 above 300 ms after dropping two indexes / p95 de crear reserva sobre 300 ms tras borrar dos índices

Status: current

Date / Fecha: 2026-12-14. Provoked on purpose in local Compose (UC-116, step 14); no real users, no real data. Blameless: the "someone" below is a role, not a person. / Provocada a propósito en Compose local; sin usuarios ni datos reales. Sin culpas: «alguien» es un rol.

## Summary / Resumen

**EN:** After `IX_Bookings_Member` and `IX_Bookings_Report` were dropped on a table with 1,000,000 bookings, `POST .../bookings` p95 went from **179 ms to 1.57 s** and throughput from **100 to 12 requests per second** under the same k6 load (10 VUs). The SLO-2 alert fired 7 minutes after the change. Recreating the two indexes brought it back to **177 ms and 101 req/s**. No errors: SLO-1 was never in danger (0% 5xx), only latency.
**ES:** Tras borrar dos índices en una tabla de 1.000.000 de reservas, el p95 de crear reserva pasó de 179 ms a 1,57 s y el throughput de 100 a 12 pedidos por segundo con la misma carga. La alerta SLO-2 disparó a los 7 minutos. Recrear los índices lo devolvió a 177 ms y 101 pedidos por segundo. Sin errores: solo latencia.

## Timeline (UTC) / Línea de tiempo

| Time | Event / Evento |
|---|---|
| 04:10:20 to 04:13:21 | Baseline: k6 `tools/k6/booking.js`, 10 VUs, 3 min. create_booking p95 179 ms, p99 203 ms, 0 failed |
| 04:13:21 | Fault injected: `DROP INDEX IX_Bookings_Member` and `IX_Bookings_Report` |
| 04:20:40 | Alert **SLO-2 p95 create booking above 300 ms** goes to firing (both windows above 300 ms and the rule's 5 minutes elapsed) |
| 04:24:23 | Load ends: p95 1.57 s, p99 1.8 s, 7,971 requests in 11 min (12 req/s), 0 failed |
| 04:27 | Indexes recreated (`tools/sql/fault-restore.sql`) |
| 04:29 | Same load: p95 177 ms, p99 200 ms, 101 req/s |

## How it was found, using only traces and metrics / Cómo se encontró

1. **Alert → dashboard.** SLO-2 firing; SLO-1 quiet. So: slow, not broken. Panel "Duration p50 / p95 / p99" shows the step at 04:13.
2. **Slowest traces** (TraceQL `{ resource.service.name = "faro-api" && name =~ "POST .*bookings/" && duration > 1s }`): all 15 inspected took 0.85 to 1.5 s.
3. **Where inside the trace?** In every one the longest span is `SELECT tenants.Spaces ... WITH (UPDLOCK, HOLDLOCK)` (0.85 to 1.5 s) and `SELECT tenants.Members ... UPDLOCK` (80 to 170 ms): that is `db.LockAsync`, **waiting for a lock**, not running a slow query. First hypothesis: a slow query is holding the lock.
4. **Who holds it?** Not visible in these traces. The `SELECT [bookings].[Bookings]` spans themselves were fast (p95 12 ms against 1 ms before). Taking the fastest slow traces (little lock wait) and subtracting the sum of the DB spans from the total showed a constant **74 to 91 ms of time in no span**, while holding the locks, right after the bookings queries.
5. **Why no span?** The SQL client span ends when `ExecuteReader` returns, and the rows of a scan are streamed afterwards, while EF reads them. The cost of the scan is in that gap. This is a blind spot of the instrumentation, not of the database; it is why the hypothesis needed a measurement.
6. **Measurement.** Member query run in SQL with `SET STATISTICS IO, TIME ON` (`MAXDOP 1`): with the two indexes dropped, **86,991 logical reads, 277 ms**; with them back, **17,429 reads, 80 ms**. The member's whole history is scanned because nothing in the table starts with `MemberId` and the only other index that covers `Start` is gone.
7. **Why throughput fell to 12 req/s.** Every request of the test is the same member, so all of them queue on the member lock; the hold time is about 80 ms (1 / 12 req/s). That is why one slow query turned into a queue and latency grew by the queue length.

## Root cause / Causa raíz

**EN:** The "bookings of this member around the date" query in create-booking has no index that fits it: `IX_Bookings_Member (MemberId, Status)` does not include `Start`, and the optimizer was quietly using `IX_Bookings_Report (TenantId, Start) INCLUDE (...)`, a covering index created for reports. Someone dropping the "report-only" index (and the "redundant" member one) left only the clustered primary key. Dropping `IX_Bookings_Member` alone was **not** enough to reproduce it (the query stayed at about 20 ms): the system had a second path.
**ES:** La consulta de «reservas de este socio cerca de la fecha» no tiene un índice que le calce; el optimizador usaba en silencio el índice de reportes. Al borrarlo, junto con el del socio, quedó solo la clave primaria.

## What worked / What did not / Qué funcionó y qué no

- Worked: SLO-2 alert (fired in 7 minutes; the 5 minute `for` and the 1 hour window account for that, a deliberate trade against noise); correlated dashboard; traces down to the lock statement; k6 to size the effect.
- Did not work: nothing in the traces pointed at the slow query directly (step 5). The first fault attempt (dropping only the member index) had no effect and the first runs were also invalidated by a k6 bug (token expiring after 5 minutes, then the anonymous rate limit answering 429); both were found by reading the metrics instead of trusting the run.
- Luck: all load used one member, which made the lock convoy easy to see; with many members the same fault would show as higher CPU and latency without the queue.

## Actions / Acciones

| Action | Where | State |
|---|---|---|
| Recreate the two indexes | `tools/sql/fault-restore.sql` | done, measured |
| A purpose-built index `(MemberId, Start)` for the member query (would avoid depending on the report index) | EF model and migration | **proposed, not applied**: needs Patricio's decision (premise: ask before code decisions) |
| Trace the time between `ExecuteReader` and the end of the read: an EF Core command interceptor or a span around the handler's query block | `Faro.Bookings` / `Faro.Observability` | proposed, not applied |
| Alert on lock wait time (SQL `wait_time` or a span-derived metric) | Grafana | proposed |
| Before dropping an index, check usage (`sys.dm_db_index_usage_stats`) | runbook | proposed |

## Reproduce / Repetir

```
docker compose exec -T sql sh -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d Faro -i /dev/stdin' < tools/sql/fault-missing-index.sql
docker run --rm -i -e API=http://host.docker.internal:5080 -e KC=http://host.docker.internal:8180 -e VUS=10 -e DURATION=11m grafana/k6 run - < tools/k6/booking.js
# undo: fault-restore.sql, then fault-cleanup.sql (deletes the 1,000,000 synthetic rows)
```
