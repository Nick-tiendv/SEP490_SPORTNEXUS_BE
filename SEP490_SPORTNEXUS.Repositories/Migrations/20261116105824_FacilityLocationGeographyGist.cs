using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FacilityLocationGeographyGist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // geometry -> geography (mét trên mặt cầu). Dòng lưu SRID 0 được gán 4326 (dữ liệu luôn là kinh độ / vĩ độ)
            migrationBuilder.Sql("""
                ALTER TABLE "Facilities" ALTER COLUMN "Location" TYPE geography (point, 4326)
                USING CASE WHEN "Location" IS NULL THEN NULL ELSE ST_SetSRID("Location", 4326)::geography END;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Facilities_Location",
                table: "Facilities",
                column: "Location")
                .Annotation("Npgsql:IndexMethod", "gist");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Facilities_Location",
                table: "Facilities");

            migrationBuilder.Sql("""ALTER TABLE "Facilities" ALTER COLUMN "Location" TYPE geometry USING "Location"::geometry;""");
        }
    }
}
