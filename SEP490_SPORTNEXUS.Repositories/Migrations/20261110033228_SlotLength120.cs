using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class SlotLength120 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1 ca = 2 tiếng: các môn đang để ca 60 phút chuyển sang 120 phút (ca đã sinh đổi bằng
            // POST /api/v1/admin/master-data/court-slots/merge-to-sport-length)
            migrationBuilder.Sql("UPDATE \"SportCategories\" SET \"DefaultSlotMinutes\" = 120 WHERE \"DefaultSlotMinutes\" = 60;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"SportCategories\" SET \"DefaultSlotMinutes\" = 60 WHERE \"DefaultSlotMinutes\" = 120;");
        }
    }
}
