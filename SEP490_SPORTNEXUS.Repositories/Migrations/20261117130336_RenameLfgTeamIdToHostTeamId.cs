using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class RenameLfgTeamIdToHostTeamId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards");

            migrationBuilder.RenameColumn(
                name: "TeamId",
                table: "LfgCards",
                newName: "HostTeamId");

            migrationBuilder.RenameIndex(
                name: "IX_LfgCards_TeamId",
                table: "LfgCards",
                newName: "IX_LfgCards_HostTeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Teams_HostTeamId",
                table: "LfgCards",
                column: "HostTeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LfgCards_Teams_HostTeamId",
                table: "LfgCards");

            migrationBuilder.RenameColumn(
                name: "HostTeamId",
                table: "LfgCards",
                newName: "TeamId");

            migrationBuilder.RenameIndex(
                name: "IX_LfgCards_HostTeamId",
                table: "LfgCards",
                newName: "IX_LfgCards_TeamId");

            migrationBuilder.AddForeignKey(
                name: "FK_LfgCards_Teams_TeamId",
                table: "LfgCards",
                column: "TeamId",
                principalTable: "Teams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
