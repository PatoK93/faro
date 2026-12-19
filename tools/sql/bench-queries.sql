-- The five report queries of UC-33. Run with `-I`. Prints logical reads and times per query.
-- Las cinco consultas de informe de UC-33. Correr con `-I`. Imprime lecturas lógicas y tiempos por consulta.
SET NOCOUNT ON;
-- Operator run: row-level security (UC-222) hides every row from a session with no tenant, so declare cross-tenant work. / Corrida de operador: la seguridad por fila (UC-222) oculta todo a una sesión sin tenant; se declara trabajo entre tenants.
EXEC sp_set_session_context N'CrossTenant', 1;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
DECLARE @t uniqueidentifier = '33333333-3333-4333-8333-333333333333';
DECLARE @from datetimeoffset = '2025-03-01', @to datetimeoffset = '2025-04-01';

PRINT '--- Q1 occupancy by location / ocupación por sede';
SELECT l.Name, SUM(DATEDIFF(MINUTE, b.[Start], b.[End])) / 60.0 AS BookedHours
FROM bookings.Bookings b JOIN tenants.Spaces s ON s.Id = b.SpaceId JOIN tenants.Locations l ON l.Id = s.LocationId
WHERE b.TenantId = @t AND b.Status IN ('Completed', 'CheckedIn', 'Confirmed') AND b.[Start] >= @from AND b.[Start] < @to
GROUP BY l.Name;

PRINT '--- Q2 revenue by month / ingresos por mes';
SELECT YEAR(b.[Start]) AS Y, MONTH(b.[Start]) AS M, SUM(b.PriceTotal) AS Revenue
FROM bookings.Bookings b
WHERE b.TenantId = @t AND b.Status = 'Completed' AND b.[Start] >= '2025-01-01' AND b.[Start] < '2026-01-01'
GROUP BY YEAR(b.[Start]), MONTH(b.[Start]) ORDER BY Y, M;

PRINT '--- Q3 no-shows by member / no-shows por miembro';
SELECT TOP (10) m.Name, COUNT(*) AS NoShows
FROM bookings.Bookings b JOIN tenants.Members m ON m.Id = b.MemberId
WHERE b.TenantId = @t AND b.Status = 'NoShow'
GROUP BY m.Name ORDER BY NoShows DESC;

PRINT '--- Q4 most used spaces / espacios más usados';
SELECT TOP (10) s.Name, COUNT(*) AS Bookings
FROM bookings.Bookings b JOIN tenants.Spaces s ON s.Id = b.SpaceId
WHERE b.TenantId = @t AND b.Status IN ('Completed', 'CheckedIn') AND b.[Start] >= @from AND b.[Start] < '2025-07-01'
GROUP BY s.Name ORDER BY Bookings DESC;

PRINT '--- Q5 included hours consumed / horas incluidas consumidas';
SELECT TOP (10) m.Name, SUM(b.IncludedHours) AS IncludedHours
FROM bookings.Bookings b JOIN tenants.Members m ON m.Id = b.MemberId
WHERE b.TenantId = @t AND b.Status IN ('Completed', 'NoShow') AND b.[Start] >= @from AND b.[Start] < @to
GROUP BY m.Name ORDER BY IncludedHours DESC;
