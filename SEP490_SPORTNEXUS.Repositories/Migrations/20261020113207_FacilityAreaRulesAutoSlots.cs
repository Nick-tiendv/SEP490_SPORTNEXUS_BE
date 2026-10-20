using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FacilityAreaRulesAutoSlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoGenerateSlots",
                table: "Facilities",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "District",
                table: "Facilities",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Province",
                table: "Facilities",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Rules",
                table: "Facilities",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TeamSize",
                table: "Courts",
                type: "integer",
                nullable: true);

            // Điền sẵn tỉnh / quận cho cơ sở cũ từ địa chỉ (chủ sân sửa lại được)
            migrationBuilder.Sql(@"UPDATE ""Facilities"" SET ""Province"" = CASE
                    WHEN ""Address"" ILIKE '%Hà Nội%' THEN 'Hà Nội'
                    WHEN ""Address"" ILIKE '%Hồ Chí Minh%' OR ""Address"" ILIKE '%HCM%' OR ""Address"" ILIKE '%Sài Gòn%' THEN 'TP. Hồ Chí Minh'
                    WHEN ""Address"" ILIKE '%Đà Nẵng%' THEN 'Đà Nẵng'
                    WHEN ""Address"" ILIKE '%Cần Thơ%' THEN 'Cần Thơ'
                    WHEN ""Address"" ILIKE '%Hải Phòng%' THEN 'Hải Phòng'
                    ELSE NULL END
                WHERE ""Province"" IS NULL AND ""Address"" IS NOT NULL;");
            migrationBuilder.Sql(@"UPDATE ""Facilities"" SET ""District"" = trim(substring(""Address"" from '((Quận|Huyện|Thị xã) [^,]+|(TP\.|Thành phố) Thủ Đức)'))
                WHERE ""District"" IS NULL AND ""Address"" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoGenerateSlots",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "District",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "Province",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "Rules",
                table: "Facilities");

            migrationBuilder.DropColumn(
                name: "TeamSize",
                table: "Courts");
        }
    }
}
