using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Đợt giá đặc biệt (Lễ / Tết / Sale) của cơ sở, chỉ chủ sân của cơ sở</summary>
    public interface IPricePeriodService
    {
        Task<ApiResponse<List<PricePeriodResponse>?>> GetAsync(Guid facilityId, Guid ownerId, DateTime? from, DateTime? to, Guid? courtId);
        Task<ApiResponse<PricePeriodChangeResponse?>> CreateAsync(Guid facilityId, Guid ownerId, PricePeriodRequest request);
        Task<ApiResponse<PricePeriodChangeResponse?>> UpdateAsync(Guid facilityId, Guid periodId, Guid ownerId, PricePeriodRequest request);
        Task<ApiResponse<PricePeriodChangeResponse?>> DeleteAsync(Guid facilityId, Guid periodId, Guid ownerId);
    }
}
