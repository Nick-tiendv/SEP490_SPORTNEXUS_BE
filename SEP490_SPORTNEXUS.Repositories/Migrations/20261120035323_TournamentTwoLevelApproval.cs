using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class TournamentTwoLevelApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefaultBracketFormat",
                table: "Tournaments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OwnerApprovedAt",
                table: "Tournaments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OwnerNote",
                table: "Tournaments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedScheduleJson",
                table: "Tournaments",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RulesFileUrl",
                table: "Tournaments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            // Giải chờ duyệt theo luồng cũ (chỉ Admin duyệt): coi như chủ sân đã qua, chờ Admin
            migrationBuilder.Sql("UPDATE \"Tournaments\" SET \"ApprovalStatus\" = 'PENDING_ADMIN' WHERE \"ApprovalStatus\" = 'PENDING';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"Tournaments\" SET \"ApprovalStatus\" = 'PENDING' WHERE \"ApprovalStatus\" IN ('PENDING_OWNER', 'PENDING_ADMIN');");

            migrationBuilder.DropColumn(
                name: "DefaultBracketFormat",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "OwnerApprovedAt",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "OwnerNote",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "RequestedScheduleJson",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "RulesFileUrl",
                table: "Tournaments");
        }
    }
}
