using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class SocialLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FacebookId",
                table: "Accounts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoogleId",
                table: "Accounts",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasPassword",
                table: "Accounts",
                type: "boolean",
                nullable: false,
                defaultValue: true); // Tài khoản cũ đều đã có mật khẩu

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_FacebookId",
                table: "Accounts",
                column: "FacebookId",
                unique: true,
                filter: "\"FacebookId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_GoogleId",
                table: "Accounts",
                column: "GoogleId",
                unique: true,
                filter: "\"GoogleId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Accounts_FacebookId",
                table: "Accounts");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_GoogleId",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "FacebookId",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "GoogleId",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "HasPassword",
                table: "Accounts");
        }
    }
}
