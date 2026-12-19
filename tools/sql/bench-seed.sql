-- Synthetic benchmark data for docs/queries.md (fictional, reproducible). Run against an empty database made by the migrations.
-- Datos sintéticos de benchmark para docs/queries.md (ficticios, reproducibles). Correr sobre una base vacía creada por las migraciones.
-- Usage / Uso: sqlcmd -S localhost -E -C -I -d FaroBench -i tools/sql/bench-seed.sql
SET NOCOUNT ON;
-- Operator run: row-level security (UC-222) hides every row from a session with no tenant, so declare cross-tenant work. / Corrida de operador: la seguridad por fila (UC-222) oculta todo a una sesión sin tenant; se declara trabajo entre tenants.
EXEC sp_set_session_context N'CrossTenant', 1;
DECLARE @t uniqueidentifier = '33333333-3333-4333-8333-333333333333';
INSERT tenants.Tenants (Id, Name, Currency, VatRate, CleaningBuffer, Status, CancellationPolicy)
VALUES (@t, 'Bench Cowork', 'Ars', 0.21, 6000000000, 'Active', '{"fullRefundBeyond":"1.00:00:00","partialRefundFrom":"02:00:00","partialRate":0.5}');
DECLARE @loc TABLE (n int, id uniqueidentifier);
INSERT @loc SELECT 1, NEWID() UNION ALL SELECT 2, NEWID();
INSERT tenants.Locations (Id, TenantId, Name, Address, TimeZone, OpeningHours, Status)
SELECT id, @t, CONCAT('Sede ', n), 'Calle Falsa 123', 'America/Argentina/Buenos_Aires', '{}', 'Active' FROM @loc;
-- 40 spaces, 200 members / 40 espacios, 200 miembros
;WITH n AS (SELECT TOP (40) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS i FROM sys.all_objects)
INSERT tenants.Spaces (Id, TenantId, LocationId, Name, Type, Capacity, HourlyRate, Attributes, Status)
SELECT NEWID(), @t, (SELECT id FROM @loc WHERE n = 1 + n.i % 2), CONCAT('Espacio ', n.i),
       CASE n.i % 4 WHEN 0 THEN 'MeetingRoom' WHEN 1 THEN 'FlexDesk' WHEN 2 THEN 'PhoneBooth' ELSE 'PrivateOffice' END,
       1 + n.i % 8, 800 + (n.i % 7) * 600, 0, 'Active' FROM n;
;WITH n AS (SELECT TOP (200) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b)
INSERT tenants.Members (Id, TenantId, Name, Email, NoShowCount, RecentNoShows, Unblocks)
SELECT NEWID(), @t, CONCAT('Miembro ', i), CONCAT('m', i, '@example.test'), 0, '[]', '[]' FROM n;
-- ~200,000 bookings over 3 years / ~200.000 reservas en 3 años
DECLARE @sp TABLE (k int identity, id uniqueidentifier); INSERT @sp SELECT Id FROM tenants.Spaces;
DECLARE @mb TABLE (k int identity, id uniqueidentifier); INSERT @mb SELECT Id FROM tenants.Members;
;WITH n AS (SELECT TOP (200000) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c),
b AS (SELECT i, DATEADD(MINUTE, 30 * (i % 20), DATEADD(HOUR, 8, CAST(DATEADD(DAY, i % 1095, '2024-01-01') AS datetimeoffset))) AS s FROM n)
INSERT bookings.Bookings (Id, TenantId, SpaceId, MemberId, Attendees, Price, PromoCode, Status, CreatedAt, ExpiresAt, CancellationReason, Refund, History, [Start], [End])
SELECT NEWID(), @t, (SELECT id FROM @sp WHERE k = 1 + b.i % 40), (SELECT id FROM @mb WHERE k = 1 + b.i % 200), 1,
       CONCAT('{"currency":"Ars","lines":[],"netAmount":', 1000 + b.i % 9000, ',"vatAmount":0,"total":', 1000 + b.i % 9000, ',"includedHoursCovered":', (b.i % 3) * 0.5, '}'),
       NULL, CASE b.i % 10 WHEN 0 THEN 'NoShow' WHEN 1 THEN 'Cancelled' ELSE 'Completed' END,
       DATEADD(DAY, -2, b.s), DATEADD(MINUTE, 15, DATEADD(DAY, -2, b.s)), NULL, NULL, '[]', b.s, DATEADD(HOUR, 1 + b.i % 3, b.s)
FROM b;
SELECT (SELECT COUNT(*) FROM bookings.Bookings) AS Bookings, (SELECT COUNT(*) FROM tenants.Spaces) AS Spaces, (SELECT COUNT(*) FROM tenants.Members) AS Members;
