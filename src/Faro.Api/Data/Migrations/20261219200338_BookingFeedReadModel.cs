using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BookingFeedReadModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BookingFeed",
                schema: "bookings",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Start = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    NeedsRelocation = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingFeed", x => new { x.TenantId, x.Start, x.BookingId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookingFeed_Member",
                schema: "bookings",
                table: "BookingFeed",
                columns: new[] { "TenantId", "MemberId", "Start" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookingFeed",
                schema: "bookings");
        }
    }
}
