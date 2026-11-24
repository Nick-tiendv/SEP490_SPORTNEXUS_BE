using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <summary>
    /// Bỏ mô hình giải tổng + bảng con: mỗi bảng con thành 1 giải độc lập (giữ id bảng con vì đăng ký, trận, lệ phí đều gắn với nó).
    /// Chép thông tin chỉ lưu ở giải tổng xuống (duyệt, khóa, lịch sân yêu cầu, điều lệ, ảnh...); giải tổng 1 bảng lấy tên giải tổng,
    /// nhiều bảng đặt tên "Giải tổng - Bảng". Nhân sự chép sang mọi bảng (phân công trọng tài theo trận của bảng); ca giữ sân, đẩy tin,
    /// bài viết, thông báo, giao dịch... gắn giải tổng chuyển sang bảng đầu tiên. Sau đó xóa dòng giải tổng và cột ParentTournamentId.
    /// Down chỉ thêm lại cột, không khôi phục giải tổng
    /// </summary>
    public partial class RemoveTournamentHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
DROP TABLE IF EXISTS _tour_map;
CREATE TEMP TABLE _tour_map AS
SELECT c.""Id"" AS child_id, c.""ParentTournamentId"" AS parent_id,
       row_number() OVER (PARTITION BY c.""ParentTournamentId"" ORDER BY c.""CreatedAt"", c.""Id"") AS rn,
       count(*) OVER (PARTITION BY c.""ParentTournamentId"") AS n
FROM ""Tournaments"" c WHERE c.""ParentTournamentId"" IS NOT NULL;

-- Giải tổng không được có đăng ký / trận (luồng cũ chặn); có thì dừng để không mất dữ liệu khi xóa giải tổng
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM ""TournamentParticipants"" x JOIN _tour_map m ON x.""TournamentId"" = m.parent_id)
       OR EXISTS (SELECT 1 FROM ""BracketMatches"" x JOIN _tour_map m ON x.""TournamentId"" = m.parent_id) THEN
        RAISE EXCEPTION 'Giải tổng có người đăng ký / trận đấu, cần xử lý tay trước khi bỏ mô hình giải tổng';
    END IF;
END $$;

UPDATE ""Tournaments"" c SET
    ""Name"" = CASE WHEN m.n = 1 OR c.""Name"" = p.""Name"" THEN p.""Name"" ELSE left(p.""Name"" || ' - ' || c.""Name"", 255) END,
    ""ApprovalStatus"" = p.""ApprovalStatus"",
    ""ApprovalNote"" = COALESCE(p.""ApprovalNote"", c.""ApprovalNote""),
    ""OwnerApprovedAt"" = COALESCE(p.""OwnerApprovedAt"", c.""OwnerApprovedAt""),
    ""OwnerNote"" = COALESCE(p.""OwnerNote"", c.""OwnerNote""),
    ""RequestedScheduleJson"" = COALESCE(c.""RequestedScheduleJson"", p.""RequestedScheduleJson""),
    ""ImageUrl"" = COALESCE(c.""ImageUrl"", p.""ImageUrl""),
    ""Rules"" = COALESCE(c.""Rules"", p.""Rules""),
    ""RulesFileUrl"" = COALESCE(c.""RulesFileUrl"", p.""RulesFileUrl""),
    ""MatchComplaintMinutes"" = COALESCE(c.""MatchComplaintMinutes"", p.""MatchComplaintMinutes""),
    ""IsLocked"" = c.""IsLocked"" OR p.""IsLocked"",
    ""LockReason"" = CASE WHEN p.""IsLocked"" AND NOT c.""IsLocked"" THEN p.""LockReason"" ELSE c.""LockReason"" END,
    ""IsDeleted"" = c.""IsDeleted"" OR p.""IsDeleted"",
    ""OrganizerCancelPenalizedAt"" = CASE WHEN m.rn = 1 THEN COALESCE(c.""OrganizerCancelPenalizedAt"", p.""OrganizerCancelPenalizedAt"") ELSE c.""OrganizerCancelPenalizedAt"" END
FROM _tour_map m JOIN ""Tournaments"" p ON p.""Id"" = m.parent_id
WHERE c.""Id"" = m.child_id;

-- Nhân sự: bảng đầu tiên giữ bản gốc, bảng khác nhận bản sao; phân công trọng tài theo bảng của trận
DROP TABLE IF EXISTS _staff_map;
CREATE TEMP TABLE _staff_map AS
SELECT s.""Id"" AS old_id, m.child_id, gen_random_uuid() AS new_id
FROM ""TournamentStaffs"" s JOIN _tour_map m ON m.parent_id = s.""TournamentId"" AND m.rn > 1;
INSERT INTO ""TournamentStaffs"" (""Id"", ""TournamentId"", ""FullName"", ""Phone"", ""Role"", ""AccountId"", ""Note"", ""CreatedAt"", ""IsDeleted"")
SELECT sm.new_id, sm.child_id, s.""FullName"", s.""Phone"", s.""Role"", s.""AccountId"", s.""Note"", s.""CreatedAt"", s.""IsDeleted""
FROM _staff_map sm JOIN ""TournamentStaffs"" s ON s.""Id"" = sm.old_id;
UPDATE ""MatchOfficials"" o SET ""TournamentStaffId"" = sm.new_id
FROM _staff_map sm, ""BracketMatches"" b
WHERE o.""TournamentStaffId"" = sm.old_id AND b.""Id"" = o.""BracketMatchId"" AND b.""TournamentId"" = sm.child_id;
UPDATE ""TournamentStaffs"" x SET ""TournamentId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TournamentId"" = m.parent_id;

-- Tham chiếu khác tới giải tổng: chuyển sang bảng đầu tiên
UPDATE ""CourtSlots"" x SET ""TournamentId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TournamentId"" = m.parent_id;
UPDATE ""CommunityPosts"" x SET ""TournamentId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TournamentId"" = m.parent_id;
UPDATE ""TournamentPrizes"" x SET ""TournamentId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TournamentId"" = m.parent_id;
UPDATE ""TournamentInvitations"" x SET ""TournamentId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TournamentId"" = m.parent_id;
UPDATE ""Promotions"" x SET ""TargetId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""TargetId"" = m.parent_id;
UPDATE ""NotificationLogs"" x SET ""ReferenceId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""ReferenceId"" = m.parent_id;
UPDATE ""NotificationBroadcasts"" x SET ""ReferenceId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""ReferenceId"" = m.parent_id;
UPDATE ""UserActivityLogs"" x SET ""ReferenceId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""ReferenceId"" = m.parent_id;
UPDATE ""FairPlayAdjustments"" x SET ""ReferenceId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""ReferenceId"" = m.parent_id;
UPDATE ""Transactions"" x SET ""ReferenceId"" = m.child_id FROM _tour_map m WHERE m.rn = 1 AND x.""ReferenceId"" = m.parent_id;

UPDATE ""Tournaments"" SET ""ParentTournamentId"" = NULL WHERE ""Id"" IN (SELECT child_id FROM _tour_map);
DELETE FROM ""Tournaments"" WHERE ""Id"" IN (SELECT parent_id FROM _tour_map);
DROP TABLE _staff_map;
DROP TABLE _tour_map;
");

            migrationBuilder.DropForeignKey(
                name: "FK_Tournaments_Tournaments_ParentTournamentId",
                table: "Tournaments");

            migrationBuilder.DropIndex(
                name: "IX_Tournaments_ParentTournamentId",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "ParentTournamentId",
                table: "Tournaments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentTournamentId",
                table: "Tournaments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tournaments_ParentTournamentId",
                table: "Tournaments",
                column: "ParentTournamentId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tournaments_Tournaments_ParentTournamentId",
                table: "Tournaments",
                column: "ParentTournamentId",
                principalTable: "Tournaments",
                principalColumn: "Id");
        }
    }
}
