using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchRatingAppliedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RatingAppliedAt",
                table: "BracketMatches",
                type: "timestamp with time zone",
                nullable: true);

            // Trận đã có kết quả trước thay đổi này đã được tính Elo ngay khi nhập tỉ số
            migrationBuilder.Sql(@"UPDATE ""BracketMatches"" SET ""RatingAppliedAt"" = COALESCE(""FinishedAt"", NOW()) WHERE ""Status"" = 'FINISHED';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RatingAppliedAt",
                table: "BracketMatches");
        }
    }
}
