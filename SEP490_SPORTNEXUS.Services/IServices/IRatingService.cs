using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Elo theo môn (chỉ tính qua trận giải đấu): của tôi, của đội, bảng xếp hạng</summary>
    public interface IRatingService
    {
        Task<ApiResponse<List<RatingResponse>?>> GetMyRatingsAsync(Guid userId);
        Task<ApiResponse<UserSportProfileResponse?>> GetUserProfileAsync(Guid userId);
        Task<ApiResponse<PagedResponse<RatingResponse>?>> GetLeaderboardAsync(Guid sportCategoryId, string? ratingType, int page, int pageSize);
    }
}
