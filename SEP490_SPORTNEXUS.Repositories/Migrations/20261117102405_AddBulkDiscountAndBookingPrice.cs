using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddBulkDiscountAndBookingPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBulkDiscountEnabled",
                table: "Facilities",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DiscountType",
                table: "Bookings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalAmount",
                table: "Bookings",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            // Đơn cũ: giá gốc = giá ca; gói định kỳ đã giảm giá trước đây gắn BULK_BOOKING
            migrationBuilder.Sql(@"UPDATE ""Bookings"" b SET ""OriginalAmount"" = GREATEST(s.""Price"", b.""TotalAmount""),
                ""DiscountType"" = CASE WHEN b.""RecurringGroupId"" IS NOT NULL AND b.""TotalAmount"" < s.""Price"" THEN 'BULK_BOOKING' ELSE NULL END
                FROM ""CourtSlots"" s WHERE s.""Id"" = b.""CourtSlotId"";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBulkDiscountEnabled",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "DiscountType",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OriginalAmount",
                table: "Bookings");
        }
    }
}
