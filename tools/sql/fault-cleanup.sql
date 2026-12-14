-- Deletes the rows added by fault-missing-index.sql. / Borra las filas agregadas por fault-missing-index.sql.
SET NOCOUNT ON;
DELETE FROM bookings.Bookings WHERE CancellationReason = 'postmortem-fault';
SELECT COUNT(*) AS BookingsNow FROM bookings.Bookings;
