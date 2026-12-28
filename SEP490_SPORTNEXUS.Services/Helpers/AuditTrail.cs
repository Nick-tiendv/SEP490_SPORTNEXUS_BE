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

        // Danh mục dùng chung
        public const string CreateSport = "CREATE_SPORT";
        public const string UpdateSport = "UPDATE_SPORT";
        public const string DeleteSport = "DELETE_SPORT";
        public const string CreateSportFormat = "CREATE_SPORT_FORMAT";
        public const string UpdateSportFormat = "UPDATE_SPORT_FORMAT";
        public const string DeleteSportFormat = "DELETE_SPORT_FORMAT";
        public const string RestoreSport = "RESTORE_SPORT";
        public const string CreatePolicyDocument = "CREATE_POLICY_DOCUMENT";
        public const string UpdatePolicyDocument = "UPDATE_POLICY_DOCUMENT";
        public const string DeletePolicyDocument = "DELETE_POLICY_DOCUMENT";
        public const string CreateAiKnowledge = "CREATE_AI_KNOWLEDGE";
        public const string UpdateAiKnowledge = "UPDATE_AI_KNOWLEDGE";
        public const string DeleteAiKnowledge = "DELETE_AI_KNOWLEDGE";
        public const string CreateAmenity = "CREATE_AMENITY";
        public const string UpdateAmenity = "UPDATE_AMENITY";
        public const string DeleteAmenity = "DELETE_AMENITY";
        public const string RestoreAmenity = "RESTORE_AMENITY";
        public const string MergeCourtSlots = "MERGE_COURT_SLOTS";

        // Thông báo hệ thống
        public const string SendBroadcast = "SEND_BROADCAST";
        public const string UpdateBroadcast = "UPDATE_BROADCAST";
        public const string CancelBroadcast = "CANCEL_BROADCAST";
        public const string RecallBroadcast = "RECALL_BROADCAST";

        // Cài đặt hệ thống
        public const string UpdateFairPlaySettings = "UPDATE_FAIR_PLAY_SETTINGS";
        public const string RunSettlement = "RUN_SETTLEMENT";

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
