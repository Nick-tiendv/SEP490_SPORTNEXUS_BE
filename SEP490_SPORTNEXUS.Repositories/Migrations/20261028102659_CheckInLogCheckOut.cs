using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CheckInLogCheckOut : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckOutType",
                table: "CheckInLogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckedOutAt",
                table: "CheckInLogs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CheckInLogs_CheckedOutAt",
                table: "CheckInLogs",
                column: "CheckedOutAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CheckInLogs_CheckedOutAt",
                table: "CheckInLogs");

            migrationBuilder.DropColumn(
                name: "CheckOutType",
                table: "CheckInLogs");

            migrationBuilder.DropColumn(
                name: "CheckedOutAt",
                table: "CheckInLogs");
        }
    }
}
