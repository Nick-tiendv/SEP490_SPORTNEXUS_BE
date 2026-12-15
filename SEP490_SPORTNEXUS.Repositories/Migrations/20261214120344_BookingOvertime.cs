using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class BookingOvertime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ActualEndAt",
                table: "Bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OvertimeFee",
                table: "Bookings",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OvertimeMinutes",
                table: "Bookings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OvertimeRecordedById",
                table: "Bookings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OvertimeSource",
                table: "Bookings",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActualEndAt",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OvertimeFee",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OvertimeMinutes",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OvertimeRecordedById",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OvertimeSource",
                table: "Bookings");
        }
    }
}
