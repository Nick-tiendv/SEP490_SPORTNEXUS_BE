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
        Task<ApiResponse<System.Collections.Generic.List<FacilityLocationResponse>>> GetLocationsAsync();
        Task<ApiResponse<FacilityReviewPageResponse?>> GetFacilityReviewsAsync(Guid facilityId, int? rating, int page, int pageSize);
        /// <summary>Cơ sở chưa duyệt / bị từ chối / bị khóa chỉ chủ sân và Admin xem được</summary>
        Task<ApiResponse<FacilityResponse?>> GetFacilityDetailsAsync(Guid id, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<FacilityResponse?>> CreateFacilityAsync(Guid ownerId, CreateFacilityRequest request);
        Task<ApiResponse<FacilityResponse?>> UpdateFacilityAsync(Guid facilityId, Guid ownerId, UpdateFacilityRequest request, bool isAdmin = false);
        Task<ApiResponse<IEnumerable<FacilityResponse>>> GetMyFacilitiesAsync(Guid ownerId);
        Task<ApiResponse<IEnumerable<FacilityBookingResponse>>> GetFacilityBookingsAsync(Guid facilityId, Guid ownerId, DateTime? date, string? status, bool isAdmin = false);
        /// <summary>Chủ sân đóng (xóa mềm) cơ sở; bị chặn khi còn đơn đặt sắp tới hoặc giải đấu chưa kết thúc</summary>
        Task<ApiResponse<object?>> CloseFacilityAsync(Guid facilityId, Guid ownerId);
        Task<ApiResponse<List<FacilityImageResponse>?>> UploadImagesAsync(Guid facilityId, Guid ownerId, List<UploadFileRequest> files);
        Task<ApiResponse<List<FacilityImageResponse>?>> DeleteImageAsync(Guid facilityId, Guid ownerId, Guid imageId);
        Task<ApiResponse<List<FacilityImageResponse>?>> SetThumbnailAsync(Guid facilityId, Guid ownerId, Guid imageId);
        Task<ApiResponse<List<AmenityResponse>?>> UpdateAmenitiesAsync(Guid facilityId, Guid ownerId, UpdateFacilityAmenitiesRequest request);
    }
}
