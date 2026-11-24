using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddLfgChallengerTeam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards");

            migrationBuilder.AddColumn<Guid>(
                name: "ChallengerTeamId",
                table: "LfgCards",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LfgCards_ChallengerTeamId",
                table: "LfgCards",
                column: "ChallengerTeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Teams_ChallengerTeamId",
                table: "LfgCards",
                column: "ChallengerTeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards",
                column: "TeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Teams_ChallengerTeamId",
                table: "LfgCards");

            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards");

            migrationBuilder.DropIndex(
                name: "IX_LfgCards_ChallengerTeamId",
                table: "LfgCards");

            migrationBuilder.DropColumn(
                name: "ChallengerTeamId",
                table: "LfgCards");

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards",
                column: "TeamId",
                principalTable: "Teams",
                principalColumn: "Id");
        }
    }
}
