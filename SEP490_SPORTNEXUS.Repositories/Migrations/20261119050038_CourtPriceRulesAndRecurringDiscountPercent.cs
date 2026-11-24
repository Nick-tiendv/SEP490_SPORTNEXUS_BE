using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CourtPriceRulesAndRecurringDiscountPercent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RecurringDiscountPercent",
                table: "Facilities",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Cơ sở đang bật ưu đãi gói định kỳ (cố định 10%) giữ mức 10%, đang tắt là 0%
            migrationBuilder.Sql("UPDATE \"Facilities\" SET \"RecurringDiscountPercent\" = 10 WHERE \"IsBulkDiscountEnabled\" = true;");

            migrationBuilder.DropColumn(
                name: "IsBulkDiscountEnabled",
                table: "Facilities");

            migrationBuilder.AddColumn<string>(
                name: "PriceRulesJson",
                table: "Courts",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBulkDiscountEnabled",
                table: "Facilities",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE \"Facilities\" SET \"IsBulkDiscountEnabled\" = true WHERE \"RecurringDiscountPercent\" > 0;");

            migrationBuilder.DropColumn(
                name: "RecurringDiscountPercent",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "PriceRulesJson",
                table: "Courts");
        }
    }
}
