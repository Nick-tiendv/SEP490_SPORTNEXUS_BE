using Microsoft.EntityFrameworkCore;
using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Khảo sát người chơi: bắt buộc trước khi tạo / nhận kèo LFG và đăng ký giải</summary>
    public static class OnboardingRules
    {
        public const string NotCompletedMessage = "Vui lòng hoàn thành khảo sát người chơi (môn, trình độ, lịch rảnh) trước khi tham gia.";

        /// <summary>Người chơi chưa làm khảo sát (chủ sân / Admin không bị chặn)</summary>
        public static Task<bool> IsMissingAsync(ApplicationDbContext context, Guid userId) =>
            context.Accounts.AnyAsync(a => a.Id == userId && a.RoleId == RoleIds.Player && a.OnboardingCompletedAt == null);
    }
}
