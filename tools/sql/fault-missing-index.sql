-- Provoked failure for the step 14 postmortem (UC-116): drops IX_Bookings_Member and IX_Bookings_Report and adds ~1,000,000 synthetic past bookings to the first tenant, so the
-- "bookings of this member around the date" query of create-booking has to scan the table. LOCAL DEVELOPMENT DATABASE ONLY. Undo: fault-restore.sql.
-- Falla provocada para el postmortem del paso 14 (UC-116): borra IX_Bookings_Member y agrega ~1.000.000 de reservas pasadas sintéticas al primer tenant, así la
-- consulta «reservas de este socio cerca de la fecha» de crear reserva debe recorrer toda la tabla. SOLO BASE LOCAL DE DESARROLLO. Deshacer: fault-restore.sql.
-- Run: docker compose exec sql sh -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d Faro -i /dev/stdin' < tools/sql/fault-missing-index.sql
SET NOCOUNT ON;
-- Operator run: row-level security (UC-222) hides every row from a session with no tenant, so declare cross-tenant work. / Corrida de operador: la seguridad por fila (UC-222) oculta todo a una sesión sin tenant; se declara trabajo entre tenants.
EXEC sp_set_session_context N'CrossTenant', 1;
-- IX_Bookings_Member alone is not enough: the optimizer falls back to IX_Bookings_Report (covering, TenantId + Start) and the query stays at ~20 ms.
-- Dropping both leaves only the clustered primary key, so the query reads the whole table. / Borrar solo IX_Bookings_Member no alcanza: el optimizador usa IX_Bookings_Report (cubriente) y la consulta sigue en ~20 ms. Borrando las dos queda solo la clave primaria y se lee toda la tabla.
DROP INDEX IF EXISTS IX_Bookings_Member ON bookings.Bookings;
DROP INDEX IF EXISTS IX_Bookings_Report ON bookings.Bookings;
DECLARE @t uniqueidentifier = (SELECT TOP (1) Id FROM tenants.Tenants ORDER BY Id);
DECLARE @sp TABLE (k int identity, id uniqueidentifier); INSERT @sp SELECT Id FROM tenants.Spaces WHERE TenantId = @t;
DECLARE @mb TABLE (k int identity, id uniqueidentifier); INSERT @mb SELECT Id FROM tenants.Members WHERE TenantId = @t;
DECLARE @ns int = (SELECT COUNT(*) FROM @sp), @nm int = (SELECT COUNT(*) FROM @mb);
;WITH n AS (SELECT TOP (1000000) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c),
b AS (SELECT i, DATEADD(MINUTE, 30 * (i % 20), DATEADD(HOUR, 8, CAST(DATEADD(DAY, i % 1095, '2023-01-01') AS datetimeoffset))) AS s FROM n)
INSERT bookings.Bookings (Id, TenantId, SpaceId, MemberId, Attendees, Price, PromoCode, Status, CreatedAt, ExpiresAt, CancellationReason, Refund, History, [Start], [End])
SELECT NEWID(), @t, (SELECT id FROM @sp WHERE k = 1 + b.i % @ns), (SELECT id FROM @mb WHERE k = 1 + b.i % @nm), 1,
       CONCAT('{"currency":"Ars","lines":[],"netAmount":', 1000 + b.i % 9000, ',"vatAmount":0,"total":', 1000 + b.i % 9000, ',"includedHoursCovered":0}'),
       NULL, 'Completed', DATEADD(DAY, -2, b.s), DATEADD(MINUTE, 15, DATEADD(DAY, -2, b.s)), 'postmortem-fault', NULL, '[]', b.s, DATEADD(HOUR, 1 + b.i % 3, b.s)
FROM b;
SELECT COUNT(*) AS BookingsNow FROM bookings.Bookings;
