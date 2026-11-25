using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <summary>
    /// Mọi giải chờ Admin duyệt, bỏ bước chủ sân đồng ý trong app: thêm hợp đồng thuê sân (ContractFileUrl),
    /// giải đang chờ chủ sân (PENDING_OWNER) chuyển sang chờ Admin (PENDING_ADMIN)
    /// </summary>
    public partial class TournamentAdminApprovalContract : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContractFileUrl",
                table: "Tournaments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.Sql(@"UPDATE ""Tournaments"" SET ""ApprovalStatus"" = 'PENDING_ADMIN' WHERE ""ApprovalStatus"" = 'PENDING_OWNER';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContractFileUrl",
                table: "Tournaments");
        }
    }
}
