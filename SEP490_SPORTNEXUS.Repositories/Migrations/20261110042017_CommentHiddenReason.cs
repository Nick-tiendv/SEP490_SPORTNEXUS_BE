using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CommentHiddenReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Một số DB (production) đã có cột này do thêm tay trước đó: chỉ thêm khi chưa có
            migrationBuilder.Sql("ALTER TABLE \"PostComments\" ADD COLUMN IF NOT EXISTS \"HiddenReason\" character varying(500) NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HiddenReason",
                table: "PostComments");
        }
    }
}
