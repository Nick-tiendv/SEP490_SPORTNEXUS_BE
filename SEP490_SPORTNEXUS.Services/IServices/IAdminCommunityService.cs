using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminCommunityService
    {
        Task<ApiResponse<PagedResponse<AdminPostListItemResponse>?>> GetPostsAsync(AdminCommunityPostFilterRequest filter);
        Task<ApiResponse<AdminPostDetailResponse?>> GetPostDetailAsync(Guid postId);
        Task<ApiResponse<object?>> HidePostAsync(Guid adminId, Guid postId, HideContentRequest request);
        Task<ApiResponse<object?>> UnhidePostAsync(Guid postId);
        Task<ApiResponse<object?>> HideCommentAsync(Guid adminId, Guid commentId, HideContentRequest request);
        Task<ApiResponse<object?>> UnhideCommentAsync(Guid commentId);
        Task<ApiResponse<AdminCommunityStatisticsResponse?>> GetStatisticsAsync(int days);
        Task<ApiResponse<object?>> BanUserAsync(Guid userId, CommunityBanRequest request);
        Task<ApiResponse<object?>> UnbanUserAsync(Guid userId);
        Task<ApiResponse<IEnumerable<CommunityBannedUserResponse>>> GetBannedUsersAsync();
    }
}
