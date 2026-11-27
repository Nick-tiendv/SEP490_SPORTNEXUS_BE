using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AdminFinanceModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CreatedById",
                table: "Vouchers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HiddenAt",
                table: "FairPlayRatings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HiddenById",
                table: "FairPlayRatings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFeePercent",
                table: "Bookings",
                type: "numeric(5,2)",
                nullable: true);

            // Đơn đã chuyển tiền trước đợt này: suy % hoa hồng từ PlatformFee / tiền chủ sân hưởng gộp (chấp nhận sai số làm tròn).
            // Đơn không suy được (đã hoàn hết, chưa chuyển tiền) để null: lần tính sau dùng % hiện tại rồi chốt luôn
            migrationBuilder.Sql(@"
UPDATE ""Bookings""
SET ""PlatformFeePercent"" = LEAST(100, GREATEST(0, ROUND(""PlatformFee"" * 100.0
    / (""PaidAmount"" + CASE WHEN ""VoucherId"" IS NOT NULL THEN ""DiscountAmount"" ELSE 0 END - ""RefundedAmount""), 2)))
WHERE ""SettledAt"" IS NOT NULL
  AND ""PaidAmount"" + CASE WHEN ""VoucherId"" IS NOT NULL THEN ""DiscountAmount"" ELSE 0 END - ""RefundedAmount"" > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedById",
                table: "Vouchers");

            migrationBuilder.DropColumn(
                name: "HiddenAt",
                table: "FairPlayRatings");

            migrationBuilder.DropColumn(
                name: "HiddenById",
                table: "FairPlayRatings");

            migrationBuilder.DropColumn(
                name: "PlatformFeePercent",
                table: "Bookings");
        }
    }
}
