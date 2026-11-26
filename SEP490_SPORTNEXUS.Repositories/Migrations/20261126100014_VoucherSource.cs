using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class VoucherSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "Vouchers",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "ADMIN");

            // Dữ liệu cũ: không gắn đơn = Admin tạo; mã 5% gắn đơn = bất khả kháng; còn lại = đền bù chủ sân hủy
            migrationBuilder.Sql(@"
UPDATE ""Vouchers"" SET ""Source"" = CASE
    WHEN ""SourceBookingId"" IS NULL THEN 'ADMIN'
    WHEN ""DiscountPercent"" = 5 THEN 'FORCE_MAJEURE'
    ELSE 'OWNER_CANCEL' END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Source",
                table: "Vouchers");
        }
    }
}
