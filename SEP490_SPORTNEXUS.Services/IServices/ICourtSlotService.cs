using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ICourtSlotService
    {
        Task<ApiResponse<object?>> GenerateCourtSlotsAsync(Guid courtId, Guid ownerId, GenerateCourtSlotsRequest request);
        /// <summary>Job: tự sinh ca cho các ngày sắp tới, trả về số ca đã tạo</summary>
        Task<int> AutoGenerateUpcomingSlotsAsync(DateTimeOffset now, int days, System.Threading.CancellationToken ct = default, Guid? courtId = null, Guid? facilityId = null);
        /// <summary>Áp dụng lại cấu hình sân con từ ngày fromDate: xóa ca trống rồi sinh lại, giữ ca đã đặt</summary>
        Task<ApiResponse<object?>> RegenerateFromAsync(Guid courtId, Guid ownerId, DateTime? fromDate, int days);
        Task<ApiResponse<IEnumerable<CourtSlotResponse>>> GetTimeGridAsync(Guid courtId, DateTime date, Guid? viewerId = null, bool isAdmin = false);
        Task<ApiResponse<CourtSlotResponse?>> UpdateSlotStatusAsync(Guid slotId, Guid ownerId, UpdateSlotStatusRequest request, bool isAdmin = false);
        Task<ApiResponse<object?>> DeleteSlotAsync(Guid slotId, Guid ownerId, bool isAdmin = false);
        Task<ApiResponse<BulkSlotResultResponse?>> BulkUpdateSlotsAsync(Guid facilityId, Guid ownerId, BulkUpdateSlotsRequest request, bool isAdmin = false);
        Task<ApiResponse<BulkSlotResultResponse?>> BulkDeleteSlotsAsync(Guid facilityId, Guid ownerId, BulkSlotFilterRequest request, bool isAdmin = false);
        Task<ApiResponse<FacilityCalendarResponse?>> GetFacilityCalendarAsync(Guid facilityId, Guid userId, DateTime date, bool isAdmin = false);
        Task<ApiResponse<FacilityCalendarRangeResponse?>> GetFacilityCalendarRangeAsync(Guid facilityId, Guid userId, DateTime from, DateTime to, bool isAdmin = false);
        Task<ApiResponse<FacilityAvailabilityResponse?>> GetFacilityAvailabilityAsync(Guid facilityId, DateTime date, Guid? categoryId);
        Task<ApiResponse<List<FacilityGenerateResultItem>?>> GenerateFacilitySlotsAsync(Guid facilityId, Guid ownerId, GenerateFacilitySlotsRequest request);
    }
}
