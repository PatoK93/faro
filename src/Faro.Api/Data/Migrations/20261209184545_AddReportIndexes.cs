using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Covering index for the report queries of UC-33 (see docs/queries.md): tenant + date range, with every column they read.
            // Índice cubriente para las consultas de informe de UC-33: tenant y rango de fechas, con todas las columnas que leen.
            migrationBuilder.Sql("CREATE INDEX IX_Bookings_Report ON Bookings (TenantId, [Start]) INCLUDE (SpaceId, MemberId, Status, [End], PriceTotal, IncludedHours)");
            migrationBuilder.Sql("CREATE INDEX IX_Bookings_NoShow ON Bookings (TenantId, MemberId) WHERE Status = 'NoShow'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IX_Bookings_NoShow ON Bookings");
            migrationBuilder.Sql("DROP INDEX IX_Bookings_Report ON Bookings");
        }
    }
}
