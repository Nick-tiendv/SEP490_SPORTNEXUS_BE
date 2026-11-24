using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddTeamSportAndLevel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SkillLevel",
                table: "Teams",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SportCategoryId",
                table: "Teams",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Teams_SportCategoryId",
                table: "Teams",
                column: "SportCategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_Teams_SportCategories_SportCategoryId",
                table: "Teams",
                column: "SportCategoryId",
                principalTable: "SportCategories",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Teams_SportCategories_SportCategoryId",
                table: "Teams");

            migrationBuilder.DropIndex(
                name: "IX_Teams_SportCategoryId",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "SkillLevel",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "SportCategoryId",
                table: "Teams");
        }
    }
}
