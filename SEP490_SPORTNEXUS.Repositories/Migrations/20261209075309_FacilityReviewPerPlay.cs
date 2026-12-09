using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class FacilityReviewPerPlay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_UserId",
                table: "FacilityReviews");

            migrationBuilder.AddColumn<Guid>(
                name: "BookingId",
                table: "FacilityReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CourtId",
                table: "FacilityReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EditedAt",
                table: "FacilityReviews",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LfgCardId",
                table: "FacilityReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TournamentId",
                table: "FacilityReviews",
                type: "uuid",
                nullable: true);

            // Gắn đánh giá cũ (còn hiệu lực) vào lượt chơi gần nhất của người viết tại cơ sở đó:
            // 1) lượt check-in gần nhất (đơn đặt sân / kèo LFG / giải đấu), 2) không có thì đơn đã CHECKED_IN gần nhất mà người đó là chủ đơn.
            // Đánh giá đã xóa và đánh giá không tìm được lượt chơi giữ nguyên (cả 3 cột null)
            migrationBuilder.Sql(@"
WITH plays AS (
    SELECT DISTINCT ON (r.""Id"") r.""Id"" AS review_id, bp.""BookingId"" AS booking_id, lp.""LfgCardId"" AS lfg_card_id, tp.""TournamentId"" AS tournament_id
    FROM ""FacilityReviews"" r
    JOIN ""CheckInLogs"" c ON c.""FacilityId"" = r.""FacilityId"" AND NOT c.""IsDeleted""
    LEFT JOIN ""BookingParticipants"" bp ON bp.""Id"" = c.""BookingParticipantId""
    LEFT JOIN ""LfgParticipants"" lp ON lp.""Id"" = c.""LfgParticipantId""
    LEFT JOIN ""TournamentParticipants"" tp ON tp.""Id"" = c.""TournamentParticipantId""
    WHERE NOT r.""IsDeleted"" AND (bp.""UserId"" = r.""UserId"" OR lp.""UserId"" = r.""UserId"" OR tp.""UserId"" = r.""UserId"")
    ORDER BY r.""Id"", c.""CheckedInAt"" DESC
)
UPDATE ""FacilityReviews"" r
SET ""BookingId"" = p.booking_id, ""LfgCardId"" = p.lfg_card_id, ""TournamentId"" = p.tournament_id
FROM plays p WHERE r.""Id"" = p.review_id;

UPDATE ""FacilityReviews"" r
SET ""BookingId"" = (
    SELECT b.""Id"" FROM ""Bookings"" b
    JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId""
    JOIN ""Courts"" ct ON ct.""Id"" = s.""CourtId""
    WHERE ct.""FacilityId"" = r.""FacilityId"" AND b.""HostId"" = r.""UserId"" AND b.""Status"" = 'CHECKED_IN' AND NOT b.""IsDeleted""
    ORDER BY s.""StartTime"" DESC LIMIT 1)
WHERE NOT r.""IsDeleted"" AND r.""BookingId"" IS NULL AND r.""LfgCardId"" IS NULL AND r.""TournamentId"" IS NULL;

UPDATE ""FacilityReviews"" r SET ""CourtId"" = s.""CourtId""
FROM ""Bookings"" b JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId""
WHERE b.""Id"" = r.""BookingId"";

UPDATE ""FacilityReviews"" r SET ""CourtId"" = s.""CourtId""
FROM ""LfgCards"" l JOIN ""Bookings"" b ON b.""Id"" = l.""BookingId"" JOIN ""CourtSlots"" s ON s.""Id"" = b.""CourtSlotId""
WHERE l.""Id"" = r.""LfgCardId"";
");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_BookingId",
                table: "FacilityReviews",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_CourtId",
                table: "FacilityReviews",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_LfgCardId",
                table: "FacilityReviews",
                column: "LfgCardId");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_TournamentId",
                table: "FacilityReviews",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_UserId_BookingId",
                table: "FacilityReviews",
                columns: new[] { "UserId", "BookingId" },
                unique: true,
                filter: "\"BookingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_UserId_LfgCardId",
                table: "FacilityReviews",
                columns: new[] { "UserId", "LfgCardId" },
                unique: true,
                filter: "\"LfgCardId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_UserId_TournamentId",
                table: "FacilityReviews",
                columns: new[] { "UserId", "TournamentId" },
                unique: true,
                filter: "\"TournamentId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_FacilityReviews_Bookings_BookingId",
                table: "FacilityReviews",
                column: "BookingId",
                principalTable: "Bookings",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_FacilityReviews_Courts_CourtId",
                table: "FacilityReviews",
                column: "CourtId",
                principalTable: "Courts",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_FacilityReviews_LfgCards_LfgCardId",
                table: "FacilityReviews",
                column: "LfgCardId",
                principalTable: "LfgCards",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_FacilityReviews_Tournaments_TournamentId",
                table: "FacilityReviews",
                column: "TournamentId",
                principalTable: "Tournaments",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FacilityReviews_Bookings_BookingId",
                table: "FacilityReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_FacilityReviews_Courts_CourtId",
                table: "FacilityReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_FacilityReviews_LfgCards_LfgCardId",
                table: "FacilityReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_FacilityReviews_Tournaments_TournamentId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_BookingId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_CourtId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_LfgCardId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_TournamentId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_UserId_BookingId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_UserId_LfgCardId",
                table: "FacilityReviews");

            migrationBuilder.DropIndex(
                name: "IX_FacilityReviews_UserId_TournamentId",
                table: "FacilityReviews");

            migrationBuilder.DropColumn(
                name: "BookingId",
                table: "FacilityReviews");

            migrationBuilder.DropColumn(
                name: "CourtId",
                table: "FacilityReviews");

            migrationBuilder.DropColumn(
                name: "EditedAt",
                table: "FacilityReviews");

            migrationBuilder.DropColumn(
                name: "LfgCardId",
                table: "FacilityReviews");

            migrationBuilder.DropColumn(
                name: "TournamentId",
                table: "FacilityReviews");

            migrationBuilder.CreateIndex(
                name: "IX_FacilityReviews_UserId",
                table: "FacilityReviews",
                column: "UserId");
        }
    }
}
