using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BookingRelocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsRelocation",
                schema: "bookings",
                table: "Bookings",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NeedsRelocation",
                schema: "bookings",
                table: "Bookings");
        }
    }
}
