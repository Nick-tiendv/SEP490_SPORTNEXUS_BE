using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminFacilityReviewService
    {
        Task<ApiResponse<PagedResponse<AdminFacilityReviewResponse>?>> GetReviewsAsync(AdminReviewFilterRequest filter);
        Task<ApiResponse<AdminFacilityReviewResponse?>> GetByIdAsync(Guid reviewId);
        Task<ApiResponse<AdminReviewStatisticsResponse?>> GetStatisticsAsync();
        Task<ApiResponse<AdminFacilityReviewResponse?>> HideAsync(Guid adminId, Guid reviewId, HideFacilityReviewRequest request);
        Task<ApiResponse<AdminFacilityReviewResponse?>> UnhideAsync(Guid reviewId);
    }
}
