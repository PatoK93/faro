using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModularSchemas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "bookings");

            migrationBuilder.EnsureSchema(
                name: "billing");

            migrationBuilder.EnsureSchema(
                name: "tenants");

            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.RenameTable(
                name: "Tenants",
                newName: "Tenants",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "Spaces",
                newName: "Spaces",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "PromoCodes",
                newName: "PromoCodes",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "Plans",
                newName: "Plans",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "Members",
                newName: "Members",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "Locations",
                newName: "Locations",
                newSchema: "tenants");

            migrationBuilder.RenameTable(
                name: "IdempotencyRecords",
                newName: "IdempotencyRecords",
                newSchema: "bookings");

            migrationBuilder.RenameTable(
                name: "Bookings",
                newName: "Bookings",
                newSchema: "bookings");

            migrationBuilder.CreateTable(
                name: "Invoices",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invoices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BookingId",
                schema: "billing",
                table: "Invoices",
                columns: new[] { "TenantId", "BookingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_TenantId_BookingId",
                schema: "notifications",
                table: "Notifications",
                columns: new[] { "TenantId", "BookingId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Invoices",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "Notifications",
                schema: "notifications");

            migrationBuilder.RenameTable(
                name: "Tenants",
                schema: "tenants",
                newName: "Tenants");

            migrationBuilder.RenameTable(
                name: "Spaces",
                schema: "tenants",
                newName: "Spaces");

            migrationBuilder.RenameTable(
                name: "PromoCodes",
                schema: "tenants",
                newName: "PromoCodes");

            migrationBuilder.RenameTable(
                name: "Plans",
                schema: "tenants",
                newName: "Plans");

            migrationBuilder.RenameTable(
                name: "Members",
                schema: "tenants",
                newName: "Members");

            migrationBuilder.RenameTable(
                name: "Locations",
                schema: "tenants",
                newName: "Locations");

            migrationBuilder.RenameTable(
                name: "IdempotencyRecords",
                schema: "bookings",
                newName: "IdempotencyRecords");

            migrationBuilder.RenameTable(
                name: "Bookings",
                schema: "bookings",
                newName: "Bookings");
        }
    }
}
