using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CourtSlotTournamentBlock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TournamentId",
                table: "CourtSlots",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourtSlots_TournamentId",
                table: "CourtSlots",
                column: "TournamentId");

            migrationBuilder.AddForeignKey(
                name: "FK_CourtSlots_Tournaments_TournamentId",
                table: "CourtSlots",
                column: "TournamentId",
                principalTable: "Tournaments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CourtSlots_Tournaments_TournamentId",
                table: "CourtSlots");

            migrationBuilder.DropIndex(
                name: "IX_CourtSlots_TournamentId",
                table: "CourtSlots");

            migrationBuilder.DropColumn(
                name: "TournamentId",
                table: "CourtSlots");
        }
    }
}
