using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IFacilityService
    {
        Task<ApiResponse<IEnumerable<FacilityResponse>>> SearchFacilitiesAsync(double? lat, double? lng, double? radius, Guid? categoryId, Guid? amenityId, string? status);
        Task<ApiResponse<PagedResponse<FacilitySearchItemResponse>?>> SearchFacilitiesAdvancedAsync(FacilitySearchRequest request);
        Task<ApiResponse<FacilityReviewPageResponse?>> GetFacilityReviewsAsync(Guid facilityId, int? rating, int page, int pageSize);
        /// <summary>Cơ sở chưa duyệt / bị từ chối / bị khóa chỉ chủ sân và Admin xem được</summary>
        Task<ApiResponse<FacilityResponse?>> GetFacilityDetailsAsync(Guid id, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<FacilityResponse?>> CreateFacilityAsync(Guid ownerId, CreateFacilityRequest request);
        Task<ApiResponse<FacilityResponse?>> UpdateFacilityAsync(Guid facilityId, Guid ownerId, UpdateFacilityRequest request, bool isAdmin = false);
        Task<ApiResponse<IEnumerable<FacilityResponse>>> GetMyFacilitiesAsync(Guid ownerId);
        Task<ApiResponse<IEnumerable<FacilityBookingResponse>>> GetFacilityBookingsAsync(Guid facilityId, Guid ownerId, DateTime? date, string? status, bool isAdmin = false);
    }
}
