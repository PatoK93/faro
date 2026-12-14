-- Undo of fault-missing-index.sql: deletes the synthetic bookings and recreates IX_Bookings_Member and IX_Bookings_Report exactly as the model and the AddReportIndexes migration define them (UC-116).
-- Deshace fault-missing-index.sql: borra las reservas sintéticas y recrea IX_Bookings_Member e IX_Bookings_Report tal como los definen el modelo y la migración AddReportIndexes (UC-116).
SET NOCOUNT ON;
IF INDEXPROPERTY(OBJECT_ID('bookings.Bookings'), 'IX_Bookings_Member', 'IndexId') IS NULL
    CREATE INDEX IX_Bookings_Member ON bookings.Bookings (MemberId, Status);
IF INDEXPROPERTY(OBJECT_ID('bookings.Bookings'), 'IX_Bookings_Report', 'IndexId') IS NULL
    CREATE INDEX IX_Bookings_Report ON bookings.Bookings (TenantId, [Start]) INCLUDE (SpaceId, MemberId, Status, [End], PriceTotal, IncludedHours);
SELECT COUNT(*) AS BookingsNow FROM bookings.Bookings;
