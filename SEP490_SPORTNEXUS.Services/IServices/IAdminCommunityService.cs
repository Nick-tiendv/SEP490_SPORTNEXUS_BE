using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Admin ẩn / bỏ ẩn bài viết, bình luận vi phạm (không cần có báo cáo)</summary>
    public interface IAdminCommunityService
    {
        Task<ApiResponse<object?>> SetPostHiddenAsync(Guid adminId, Guid postId, bool hidden, string? reason);
        Task<ApiResponse<object?>> SetCommentHiddenAsync(Guid adminId, Guid commentId, bool hidden, string? reason);
        Task<ApiResponse<object?>> GetHiddenContentAsync();
    }
}
