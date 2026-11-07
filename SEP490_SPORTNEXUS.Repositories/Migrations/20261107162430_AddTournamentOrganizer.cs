using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddTournamentOrganizer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovalNote",
                table: "Tournaments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovalStatus",
                table: "Tournaments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "APPROVED");

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizerId",
                table: "Tournaments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFee",
                table: "Tournaments",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            // Giải đã có: Ban tổ chức là chủ sân của cơ sở tổ chức giải
            migrationBuilder.Sql(
                "UPDATE \"Tournaments\" t SET \"OrganizerId\" = f.\"OwnerId\" FROM \"Facilities\" f WHERE t.\"FacilityId\" = f.\"Id\";");

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_OrganizerId",
                table: "Tournaments",
                column: "OrganizerId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tournaments_Accounts_OrganizerId",
                table: "Tournaments",
                column: "OrganizerId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tournaments_Accounts_OrganizerId",
                table: "Tournaments");

            migrationBuilder.DropIndex(
                name: "IX_Tournaments_OrganizerId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "ApprovalNote",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "OrganizerId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "PlatformFee",
                table: "Tournaments");
        }
    }
}
