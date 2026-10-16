using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FacilityApprovalAndLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "Facilities",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                // Cơ sở đã có từ trước coi như đã được duyệt
                defaultValue: "APPROVED");

            migrationBuilder.AddColumn<bool>(
                name: "IsLocked",
                table: "Facilities",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LockedAt",
                table: "Facilities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LockedById",
                table: "Facilities",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LockedReason",
                table: "Facilities",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectReason",
                table: "Facilities",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "Facilities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedById",
                table: "Facilities",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "IsLocked",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "LockedAt",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "LockedById",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "LockedReason",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "RejectReason",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "ReviewedById",
                table: "Facilities");
        }
    }
}
