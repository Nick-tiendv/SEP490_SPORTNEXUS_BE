using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <summary>
    /// Gộp vai trò nhân sự giải SCORER (người nhập điểm) vào REFEREE (trọng tài). Chỉ đổi dữ liệu, không đổi schema
    /// nên không có file Designer / không đổi snapshot.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261125090000_MergeScorerIntoReferee")]
    public partial class MergeScorerIntoReferee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE \"TournamentStaffs\" SET \"Role\" = 'REFEREE' WHERE \"Role\" = 'SCORER';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Không biết dòng nào từng là SCORER: giữ nguyên REFEREE
        }
    }
}
