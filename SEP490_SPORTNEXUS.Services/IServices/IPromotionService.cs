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
        Task<ApiResponse<PagedResponse<PromotionResponse>?>> GetPromotionsAsync(Guid? ownerId, string? targetType, bool activeOnly, int page, int pageSize);
    }
}
