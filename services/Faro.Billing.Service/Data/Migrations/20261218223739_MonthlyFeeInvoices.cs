using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Billing.Service.Data.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyFeeInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_BookingId",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.AlterColumn<Guid>(
                name: "BookingId",
                schema: "billing",
                table: "Invoices",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "billing",
                table: "Invoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Booking");

            migrationBuilder.AddColumn<Guid>(
                name: "MemberId",
                schema: "billing",
                table: "Invoices",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Period",
                schema: "billing",
                table: "Invoices",
                type: "nvarchar(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BookingId",
                schema: "billing",
                table: "Invoices",
                columns: new[] { "TenantId", "BookingId" },
                unique: true,
                filter: "[BookingId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_MemberId_Period",
                schema: "billing",
                table: "Invoices",
                columns: new[] { "TenantId", "MemberId", "Period" },
                unique: true,
                filter: "[Period] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_BookingId",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_MemberId_Period",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "MemberId",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "Period",
                schema: "billing",
                table: "Invoices");

            migrationBuilder.AlterColumn<Guid>(
                name: "BookingId",
                schema: "billing",
                table: "Invoices",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BookingId",
                schema: "billing",
                table: "Invoices",
                columns: new[] { "TenantId", "BookingId" },
                unique: true);
        }
    }
}
