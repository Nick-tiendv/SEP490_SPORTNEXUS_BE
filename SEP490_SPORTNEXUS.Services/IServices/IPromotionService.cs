using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Gói đẩy cơ sở / giải đấu lên đầu danh sách</summary>
    public interface IPromotionService
    {
        Task<ApiResponse<IEnumerable<PromotionPackageResponse>>> GetPackagesAsync(string? targetType, bool includeInactive);
        Task<ApiResponse<PromotionPackageResponse?>> CreatePackageAsync(PromotionPackageRequest request);
        Task<ApiResponse<PromotionPackageResponse?>> UpdatePackageAsync(Guid id, PromotionPackageRequest request);
        Task<ApiResponse<object?>> DeletePackageAsync(Guid id);
        Task<ApiResponse<PromotionResponse?>> PurchaseAsync(Guid ownerId, PurchasePromotionRequest request);
        Task<ApiResponse<PromotionPageResponse?>> GetPromotionsAsync(Guid? ownerId, string? targetType, bool activeOnly, int page, int pageSize, string? status = null, string? keyword = null);
        /// <summary>Admin gỡ 1 lượt đẩy tin: kết thúc ngay, hoàn phần ngày chưa dùng, báo chủ sân</summary>
        Task<ApiResponse<PromotionResponse?>> EndPromotionAsync(Guid adminId, Guid promotionId, EndPromotionRequest request);
        /// <summary>Admin gợi ý chủ sân mua gói đẩy tin cho cơ sở (gửi thông báo có deep-link)</summary>
        Task<ApiResponse<PromotionRecommendationResponse?>> RecommendAsync(Guid adminId, Guid facilityId, RecommendPromotionRequest request);
        /// <summary>Chủ sân xem gợi ý (mở từ thông báo)</summary>
        Task<ApiResponse<PromotionRecommendationResponse?>> GetRecommendationAsync(Guid ownerId, Guid recommendationId);
    }
}
