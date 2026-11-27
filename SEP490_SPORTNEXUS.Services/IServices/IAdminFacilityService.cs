using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>Admin quản lý cơ sở: xem toàn bộ, duyệt / từ chối, khóa / mở khóa, thống kê</summary>
    public interface IAdminFacilityService
    {
        Task<ApiResponse<PagedResponse<AdminFacilityListItemResponse>?>> GetFacilitiesAsync(AdminFacilityFilterRequest filter);
        Task<ApiResponse<AdminFacilityDetailResponse?>> GetFacilityDetailAsync(Guid facilityId);
        Task<ApiResponse<AdminFacilityStatisticsResponse>> GetStatisticsAsync();
        Task<ApiResponse<AdminCourtStatisticsResponse?>> GetCourtStatisticsAsync(Guid facilityId, DateTime? from, DateTime? to);
        Task<ApiResponse<object?>> ApproveAsync(Guid adminId, Guid facilityId);
        Task<ApiResponse<object?>> RejectAsync(Guid adminId, Guid facilityId, RejectFacilityRequest request);
        Task<ApiResponse<object?>> LockAsync(Guid adminId, Guid facilityId, LockFacilityRequest request);
        Task<ApiResponse<object?>> UnlockAsync(Guid adminId, Guid facilityId);
    }

    /// <summary>Admin quản lý dữ liệu danh mục: môn thể thao, tiện ích</summary>
    public interface IAdminMasterDataService
    {
        /// <summary>Gộp các ca trống sắp tới ngắn hơn thời lượng của môn (vd ca 60 phút cũ) thành ca đúng thời lượng (120 phút)</summary>
        Task<ApiResponse<object?>> MergeCourtSlotsToSportLengthAsync(Guid? adminId = null);
        Task<ApiResponse<IEnumerable<AdminSportCategoryResponse>>> GetSportsAsync(bool includeDeleted);
        // adminId: Admin thực hiện, ghi vào AuditLogs
        Task<ApiResponse<AdminSportCategoryResponse?>> CreateSportAsync(SportCategoryRequest request, Guid? adminId = null);
        Task<ApiResponse<AdminSportCategoryResponse?>> UpdateSportAsync(Guid id, SportCategoryRequest request, Guid? adminId = null);
        Task<ApiResponse<object?>> DeleteSportAsync(Guid id, Guid? adminId = null);
        Task<ApiResponse<AdminSportCategoryResponse?>> RestoreSportAsync(Guid id, Guid? adminId = null);

        Task<ApiResponse<IEnumerable<AdminAmenityResponse>>> GetAmenitiesAsync(bool includeDeleted);
        Task<ApiResponse<AdminAmenityResponse?>> CreateAmenityAsync(AmenityRequest request, Guid? adminId = null);
        Task<ApiResponse<AdminAmenityResponse?>> UpdateAmenityAsync(Guid id, AmenityRequest request, Guid? adminId = null);
        Task<ApiResponse<object?>> DeleteAmenityAsync(Guid id, Guid? adminId = null);
        Task<ApiResponse<AdminAmenityResponse?>> RestoreAmenityAsync(Guid id, Guid? adminId = null);
    }
}
