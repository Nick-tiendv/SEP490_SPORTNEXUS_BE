using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class MultiSportConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxTeamSize",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinTeamSize",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefaultSlotMinutes",
                table: "SportCategories",
                type: "integer",
                nullable: false,
                defaultValue: 60); // môn đang có: ca 60 phút

            migrationBuilder.AddColumn<int>(
                name: "MaxTeamSize",
                table: "SportCategories",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinTeamSize",
                table: "SportCategories",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScoringRule",
                table: "SportCategories",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CourtType",
                table: "Courts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsIndoor",
                table: "Courts",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxPlayers",
                table: "Courts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SurfaceType",
                table: "Courts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaxTeamSize",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "MinTeamSize",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "DefaultSlotMinutes",
                table: "SportCategories");

            migrationBuilder.DropColumn(
                name: "MaxTeamSize",
                table: "SportCategories");

            migrationBuilder.DropColumn(
                name: "MinTeamSize",
                table: "SportCategories");

            migrationBuilder.DropColumn(
                name: "ScoringRule",
                table: "SportCategories");

            migrationBuilder.DropColumn(
                name: "CourtType",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "IsIndoor",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "MaxPlayers",
                table: "Courts");

            migrationBuilder.DropColumn(
                name: "SurfaceType",
                table: "Courts");
        }
    }
}
