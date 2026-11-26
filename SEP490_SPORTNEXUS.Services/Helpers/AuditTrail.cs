using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.System;
using System;
using System.Text.Json;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Ghi lịch sử thay đổi vào bảng AuditLogs (giá trị cũ / mới dạng JSON); lưu cùng SaveChanges của luồng gọi</summary>
    public static class AuditTrail
    {
        public const string UpdateAvatar = "UPDATE_AVATAR";
        public const string UpdateProfile = "UPDATE_PROFILE";
        public const string ChangePhone = "CHANGE_PHONE";
        public const string UpdateTeamLogo = "UPDATE_TEAM_LOGO";
        public const string TransferTeamCaptain = "TRANSFER_TEAM_CAPTAIN";
        public const string HideCommunityPost = "HIDE_COMMUNITY_POST";
        public const string UnhideCommunityPost = "UNHIDE_COMMUNITY_POST";
        public const string HideCommunityComment = "HIDE_COMMUNITY_COMMENT";
        public const string UnhideCommunityComment = "UNHIDE_COMMUNITY_COMMENT";

        public static void Add(ApplicationDbContext context, Guid? userId, string action, string table, object? oldValues, object? newValues) =>
            context.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(), UserId = userId, Action = action, TableName = table,
                OldValues = oldValues == null ? null : JsonSerializer.Serialize(oldValues),
                NewValues = newValues == null ? null : JsonSerializer.Serialize(newValues),
                CreatedAt = DateTimeOffset.UtcNow
            });
    }
}
