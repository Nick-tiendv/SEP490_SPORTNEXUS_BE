using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Socials;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Điểm Fair Play thang 0-100 (tài khoản mới 100), tính theo sự kiện; mọi lần cộng / trừ đều ghi vào FairPlayAdjustments (lịch sử điểm):
    /// - Dưới mức tối thiểu (mặc định 30) thì không được tạo / nhận suất LFG.
    /// - Dưới 40: mỗi ngày tự hồi 1 điểm cho tới 40. Trên 40 chỉ tăng nhờ được người chơi khác đánh giá tốt.
    /// - Sau mỗi trận (hết hạn đánh giá), cộng điểm từng phiếu: 1★ -3, 2★ -1, 3★ 0, 4★ +1, 5★ +2. Phiếu của tài khoản mới (chơi dưới 5 trận)
    ///   chỉ có sức nặng 1/3. Đánh giá 1-2 sao bắt buộc chọn lý do. Bị rớt quá 10 điểm trong 1 trận (nghi review bombing) thì chưa trừ,
    ///   hệ thống tạo ticket chờ Admin xem xét.
    /// - Không đến check-in hoặc check-in trễ quá 15 phút: -10. Hủy suất / hủy kèo LFG đã chốt (trong vòng 48 giờ trước giờ chơi), chủ kèo tự hủy kèo: -10.
    /// - Kèo đối kháng (Team vs Team): người đi cùng nhóm do người đại diện mời thì điểm cộng / trừ tính cho người đại diện.
    /// </summary>
    public static class FairPlayRules
    {
        public const string MinClaimScoreKey = "FairPlayMinClaimScore";
        public const decimal DefaultMinClaimScore = 30m;
        public const decimal MaxScore = 100m;
        /// <summary>Điểm tự hồi tối đa tới mức này</summary>
        public const decimal RecoveryCap = 40m;
        public const decimal RecoveryPerDay = 1m;
        public const decimal NoShowPenalty = -10m;
        public const decimal LatePenalty = -10m;
        public const decimal LateCancelPenalty = -10m;
        public const decimal HostCancelPenalty = -10m;
        /// <summary>Chủ kèo hủy kèo đã chốt (dưới 48 giờ trước giờ chơi)</summary>
        public const decimal HostLockedCancelPenalty = -20m;
        /// <summary>Chủ sân hủy đơn của khách với lý do chính đáng, dưới 48 giờ trước giờ chơi</summary>
        public const decimal OwnerLateCancelPenalty = -10m;
        /// <summary>Chủ sân hủy đơn của khách với lý do không chính đáng, dưới 48 giờ trước giờ chơi</summary>
        public const decimal OwnerUnjustifiedLateCancelPenalty = -20m;
        /// <summary>Chủ sân hủy đơn của khách với lý do không chính đáng, từ 48 giờ trước giờ chơi</summary>
        public const decimal OwnerUnjustifiedCancelPenalty = -10m;
        /// <summary>Ban tổ chức tự hủy giải đã duyệt và đã có người đăng ký</summary>
        public const decimal OrganizerCancelPenalty = -20m;
        /// <summary>Điểm Fair Play tối thiểu để được tạo giải đấu mới</summary>
        public const decimal MinOrganizerScore = 80m;
        /// <summary>Check-in sau giờ bắt đầu quá khoảng này tính là trễ</summary>
        public static readonly TimeSpan LateAfter = TimeSpan.FromMinutes(15);

        // Nguồn của một lần cộng / trừ điểm
        public const string SourceAdmin = "ADMIN";
        public const string SourceReport = "REPORT";
        public const string SourceRating = "RATING";
        public const string SourceNoShow = "NO_SHOW";
        public const string SourceLate = "LATE";
        public const string SourceCancel = "CANCEL";
        public const string SourceRecovery = "RECOVERY";

        /// <summary>Điểm cộng / trừ của 1 phiếu đánh giá theo số sao</summary>
        public static decimal VoteDelta(int score) => score switch { <= 1 => -3m, 2 => -1m, 3 => 0m, 4 => 1m, _ => 2m };

        /// <summary>Người đánh giá chơi dưới số trận này (lượt check-in) là tài khoản mới: phiếu chỉ có sức nặng NewReviewerWeight</summary>
        public const int NewReviewerMatchThreshold = 5;
        public const decimal NewReviewerWeight = 1m / 3m;

        /// <summary>Trọng số phiếu theo số trận người đánh giá đã chơi</summary>
        public static decimal VoteWeight(int reviewerMatches) => reviewerMatches < NewReviewerMatchThreshold ? NewReviewerWeight : 1m;

        /// <summary>Rớt quá số điểm này trong 1 trận (chỉ tính phần đánh giá) thì treo lại, tạo ticket cho Admin xem xét</summary>
        public const decimal ReviewBombingThreshold = 10m;

        /// <summary>Lý do bắt buộc khi đánh giá 1-2 sao</summary>
        public const int OtherReasonId = 4;
        public static readonly IReadOnlyDictionary<int, string> ReviewReasons = new Dictionary<int, string>
        {
            [1] = "Bỏ về giữa chừng",
            [2] = "Chửi thề, xúc phạm",
            [3] = "Cố ý phạm lỗi, chơi xấu",
            [OtherReasonId] = "Khác"
        };

        /// <summary>Số trận (lượt check-in sân / kèo / giải) của từng người</summary>
        public static async Task<Dictionary<Guid, int>> PlayedMatchesAsync(ApplicationDbContext context, IReadOnlyCollection<Guid> userIds, CancellationToken ct = default)
        {
            var rows = await context.CheckInLogs.AsNoTracking().Where(c => !c.IsDeleted)
                .Select(c => c.BookingParticipantId != null ? (Guid?)c.BookingParticipant!.UserId
                    : c.LfgParticipantId != null ? c.LfgParticipant!.UserId
                    : c.TournamentParticipant!.UserId)
                .Where(u => u != null && userIds.Contains(u.Value))
                .GroupBy(u => u!.Value).Select(g => new { g.Key, Count = g.Count() })
                .ToListAsync(ct);
            return rows.ToDictionary(r => r.Key, r => r.Count);
        }

        /// <summary>
        /// Cộng / trừ điểm cho người chơi và ghi lịch sử (chưa SaveChanges). Điểm luôn nằm trong 0 - 100; maxScore giới hạn thêm mức trần
        /// (vd tự hồi chỉ tới 40). Trả về số điểm thực tế đã cộng / trừ (0 nếu không đổi, khi đó không ghi lịch sử)
        /// </summary>
        public static async Task<decimal> ApplyAsync(ApplicationDbContext context, Guid userId, decimal delta, string source, string reason,
            Guid? referenceId = null, Guid? createdById = null, decimal? maxScore = null)
        {
            if (delta == 0) return 0;
            var account = context.Accounts.Local.FirstOrDefault(a => a.Id == userId)
                ?? await context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account == null || account.IsDeleted) return 0;

            var old = account.FairPlayScore;
            var cap = Math.Min(MaxScore, maxScore ?? MaxScore);
            var target = old + delta;
            // Trần chỉ chặn chiều tăng: điểm đang trên trần (vd tự hồi tới 40 khi đang 45) thì giữ nguyên
            if (delta > 0) target = Math.Min(target, Math.Max(cap, old));
            var newScore = Math.Round(Math.Clamp(target, 0m, MaxScore), 2);
            var applied = newScore - old;
            if (applied == 0) return 0;

            account.FairPlayScore = newScore;
            context.FairPlayAdjustments.Add(new FairPlayAdjustment
            {
                Id = Guid.NewGuid(), UserId = userId, Delta = applied, ScoreAfter = newScore, Source = source,
                Reason = reason.Length > 500 ? reason[..500] : reason, ReferenceId = referenceId, CreatedById = createdById,
                CreatedAt = DateTimeOffset.UtcNow
            });
            return applied;
        }

        public static async Task<decimal> GetMinClaimScoreAsync(ApplicationDbContext context)
        {
            var value = await context.SystemSettings.AsNoTracking().Where(s => s.Key == MinClaimScoreKey).Select(s => s.Value).FirstOrDefaultAsync();
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 && v <= MaxScore ? v : DefaultMinClaimScore;
        }

        /// <summary>Lý do không được tạo kèo / nhận suất LFG, null = được phép</summary>
        public static async Task<string?> GetClaimBlockReasonAsync(ApplicationDbContext context, Guid userId)
        {
            var user = await context.Accounts.AsNoTracking().Where(a => a.Id == userId)
                .Select(a => new { a.FairPlayScore, a.IsClaimBanned, a.ClaimBanReason, a.ClaimBannedUntil }).FirstOrDefaultAsync();
            if (user == null) return "Không tìm thấy tài khoản.";
            if (user.IsClaimBanned && (user.ClaimBannedUntil == null || user.ClaimBannedUntil > DateTimeOffset.UtcNow))
            {
                var until = user.ClaimBannedUntil.HasValue ? $" đến {VietnamTime.ToVietnam(user.ClaimBannedUntil.Value):dd/MM/yyyy HH:mm}" : "";
                return $"Bạn đang bị cấm tham gia ghép kèo{until}. Lý do: {user.ClaimBanReason}";
            }
            var min = await GetMinClaimScoreAsync(context);
            if (user.FairPlayScore < min)
                return $"Điểm Fair Play của bạn ({user.FairPlayScore:0.##}) thấp hơn mức tối thiểu {min:0.##} để tham gia ghép kèo. Điểm sẽ tự hồi 1 điểm mỗi ngày tới {RecoveryCap:0}.";
            return null;
        }
    }
}
