using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class LfgGroupMatching : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "InviteExpiresAt",
                table: "LfgParticipants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvitedById",
                table: "LfgParticipants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PaidById",
                table: "LfgParticipants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Side",
                table: "LfgParticipants",
                type: "character varying(1)",
                maxLength: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SideSize",
                table: "LfgCards",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InviteExpiresAt",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "InvitedById",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "PaidById",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "Side",
                table: "LfgParticipants");

            migrationBuilder.DropColumn(
                name: "SideSize",
                table: "LfgCards");
        }
    }
}
