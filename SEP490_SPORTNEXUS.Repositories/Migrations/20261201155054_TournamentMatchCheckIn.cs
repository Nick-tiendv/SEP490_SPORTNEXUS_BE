using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class TournamentMatchCheckIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BracketMatchId",
                table: "CheckInLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CheckInLogs_BracketMatchId",
                table: "CheckInLogs",
                column: "BracketMatchId");

            migrationBuilder.AddForeignKey(
                name: "FK_CheckInLogs_BracketMatches_BracketMatchId",
                table: "CheckInLogs",
                column: "BracketMatchId",
                principalTable: "BracketMatches",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CheckInLogs_BracketMatches_BracketMatchId",
                table: "CheckInLogs");

            migrationBuilder.DropIndex(
                name: "IX_CheckInLogs_BracketMatchId",
                table: "CheckInLogs");

            migrationBuilder.DropColumn(
                name: "BracketMatchId",
                table: "CheckInLogs");
        }
    }
}
