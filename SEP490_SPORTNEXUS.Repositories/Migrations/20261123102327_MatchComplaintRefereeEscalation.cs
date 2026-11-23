using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class MatchComplaintRefereeEscalation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EscalatedAt",
                table: "SystemReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EscalatedReason",
                table: "SystemReports",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EscalationClosedAt",
                table: "SystemReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsEscalatedToAdmin",
                table: "SystemReports",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OrganizerDecidedAt",
                table: "SystemReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrganizerDecisionNote",
                table: "SystemReports",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefereeNote",
                table: "SystemReports",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RefereeSubmittedAt",
                table: "SystemReports",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RefereeUserId",
                table: "SystemReports",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EscalatedAt",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "EscalatedReason",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "EscalationClosedAt",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "IsEscalatedToAdmin",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "OrganizerDecidedAt",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "OrganizerDecisionNote",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "RefereeNote",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "RefereeSubmittedAt",
                table: "SystemReports");

            migrationBuilder.DropColumn(
                name: "RefereeUserId",
                table: "SystemReports");
        }
    }
}
