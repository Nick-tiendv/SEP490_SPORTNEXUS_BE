using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddTournamentTier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxRating",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinRatedMatches",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinRating",
                table: "Tournaments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "Tournaments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "EXCHANGE");

            migrationBuilder.AddColumn<string>(
                name: "Tier",
                table: "Tournaments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "AMATEUR");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaxRating",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "MinRatedMatches",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "MinRating",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "Tier",
                table: "Tournaments");
        }
    }
}
