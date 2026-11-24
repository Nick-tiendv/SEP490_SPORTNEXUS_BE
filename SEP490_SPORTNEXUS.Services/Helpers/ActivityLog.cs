using SEP490_SPORTNEXUS_BE.Repositories;
using SEP490_SPORTNEXUS_BE.Repositories.Entities.Identities;
using System;

namespace SEP490_SPORTNEXUS_BE.Services.Helpers
{
    /// <summary>Ghi hành vi người dùng để gợi ý (thêm vào context, luồng gọi SaveChanges)</summary>
    public static class ActivityLog
    {
        public const string BookCourt = "BOOK_COURT";
        public const string CreateLfg = "CREATE_LFG";
        public const string ClaimLfg = "CLAIM_LFG";
        public const string RegisterTournament = "REGISTER_TOURNAMENT";

        public static void Add(ApplicationDbContext context, Guid userId, string action, Guid? sportCategoryId, Guid? facilityId, Guid? referenceId, DateTimeOffset? playTime) =>
            context.UserActivityLogs.Add(new UserActivityLog
            {
                Id = Guid.NewGuid(), UserId = userId, Action = action, SportCategoryId = sportCategoryId,
                FacilityId = facilityId, ReferenceId = referenceId, PlayTime = playTime
            });
    }
}
