using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IFacilityReviewService
    {
        Task<ApiResponse<FacilityReviewEligibilityResponse?>> CheckEligibilityAsync(Guid userId, FacilityReviewTargetRequest request);
        Task<ApiResponse<MyFacilityReviewResponse?>> CreateAsync(Guid userId, CreateFacilityReviewRequest request);
        Task<ApiResponse<MyFacilityReviewResponse?>> UpdateAsync(Guid userId, Guid reviewId, UpdateFacilityReviewRequest request);
        Task<ApiResponse<object?>> DeleteAsync(Guid userId, Guid reviewId, bool isAdmin = false);
        Task<ApiResponse<MyFacilityReviewResponse?>> GetByIdAsync(Guid reviewId);
        Task<ApiResponse<PagedResponse<MyFacilityReviewResponse>?>> GetMyReviewsAsync(Guid userId, int page, int pageSize);
    }
}
