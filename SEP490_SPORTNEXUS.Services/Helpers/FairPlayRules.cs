using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>
    /// Điểm Fair Play thang 0-100: trung bình các đánh giá 1-5 sao chưa bị ẩn quy về thang 100 (x20; chưa có đánh giá = 100)
    /// cộng tổng các lần Admin điều chỉnh / phạt khi xử lý khiếu nại
    /// </summary>
    public static class FairPlayRules
    {
        public const string MinClaimScoreKey = "FairPlayMinClaimScore";
        public const decimal DefaultMinClaimScore = 50m;
        public const decimal MaxScore = 100m;

        /// <summary>Tính lại điểm; newRatingScore / pendingDelta là đánh giá / điều chỉnh vừa thêm nhưng chưa lưu</summary>
        public static async Task<decimal> ComputeAsync(ApplicationDbContext context, Guid userId, int? newRatingScore = null, decimal pendingDelta = 0)
        {
            var scores = await context.FairPlayRatings.AsNoTracking()
                .Where(r => r.RevieweeId == userId && !r.IsHidden && !r.IsDeleted)
                .Select(r => r.Score).ToListAsync();
            if (newRatingScore.HasValue) scores.Add(newRatingScore.Value);
            decimal baseScore = scores.Count == 0 ? MaxScore : (decimal)scores.Average() * 20m;
            decimal adjustments = await context.FairPlayAdjustments.AsNoTracking()
                .Where(a => a.UserId == userId && !a.IsDeleted).SumAsync(a => (decimal?)a.Delta) ?? 0;
            return Math.Round(Math.Clamp(baseScore + adjustments + pendingDelta, 0m, MaxScore), 2);
        }

        public static async Task RecomputeAsync(ApplicationDbContext context, Guid userId, int? newRatingScore = null, decimal pendingDelta = 0)
        {
            var account = await context.Accounts.FirstOrDefaultAsync(a => a.Id == userId);
            if (account != null) account.FairPlayScore = await ComputeAsync(context, userId, newRatingScore, pendingDelta);
        }

        public static async Task<decimal> GetMinClaimScoreAsync(ApplicationDbContext context)
        {
            var value = await context.SystemSettings.AsNoTracking().Where(s => s.Key == MinClaimScoreKey).Select(s => s.Value).FirstOrDefaultAsync();
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 && v <= MaxScore ? v : DefaultMinClaimScore;
        }

        /// <summary>Lý do không được nhận suất Flash Claim, null = được nhận</summary>
        public static async Task<string?> GetClaimBlockReasonAsync(ApplicationDbContext context, Guid userId)
        {
            var user = await context.Accounts.AsNoTracking().Where(a => a.Id == userId)
                .Select(a => new { a.FairPlayScore, a.IsClaimBanned, a.ClaimBanReason, a.ClaimBannedUntil }).FirstOrDefaultAsync();
            if (user == null) return "Không tìm thấy tài khoản.";
            if (user.IsClaimBanned && (user.ClaimBannedUntil == null || user.ClaimBannedUntil > DateTimeOffset.UtcNow))
            {
                var until = user.ClaimBannedUntil.HasValue ? $" đến {VietnamTime.ToVietnam(user.ClaimBannedUntil.Value):dd/MM/yyyy HH:mm}" : "";
                return $"Bạn đang bị cấm nhận suất ghép kèo{until}. Lý do: {user.ClaimBanReason}";
            }
            var min = await GetMinClaimScoreAsync(context);
            if (user.FairPlayScore < min)
                return $"Điểm Fair Play của bạn ({user.FairPlayScore:0.##}) thấp hơn mức tối thiểu {min:0.##} để nhận suất ghép kèo.";
            return null;
        }
    }
}
