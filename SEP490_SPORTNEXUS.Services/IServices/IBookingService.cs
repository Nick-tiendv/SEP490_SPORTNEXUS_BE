using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IBookingService
    {
        // Role Player / User
        Task<ApiResponse<object?>> CreateBookingAsync(Guid hostId, CreateBookingRequest request);
        /// <summary>Giữ chỗ tạm các ca (Locking, HeldUntil) khi sang trang thanh toán; nhả các ca đang giữ trước đó</summary>
        Task<ApiResponse<object?>> HoldSlotsAsync(Guid userId, CreateBookingRequest request);
        /// <summary>Nhả mọi ca người dùng đang giữ chỗ tạm</summary>
        Task<ApiResponse<object?>> ReleaseHoldsAsync(Guid userId);
        /// <summary>Trả về Available các ca giữ chỗ tạm đã quá hạn (job định kỳ)</summary>
        Task<int> ExpireSlotHoldsAsync(DateTimeOffset now);
        /// <summary>Các lịch chơi (đơn đặt sân / kèo) của người dùng trùng giờ với các ca sắp đặt, để FE hỏi "có muốn tiếp tục đặt không"</summary>
        Task<ApiResponse<ScheduleConflictResponse?>> CheckScheduleConflictsAsync(Guid userId, CreateBookingRequest request);
        /// <summary>Người tạo đơn chia tiền trả nốt phần những người chưa góp để xác nhận đơn ngay</summary>
        Task<ApiResponse<object?>> PayRemainingAsync(Guid hostId, Guid bookingId);
        /// <summary>Đơn chia tiền quá hạn chưa đủ người trả: tự hủy, hoàn tiền người đã trả</summary>
        Task<int> ExpireUnpaidSplitBookingsAsync(DateTimeOffset now);
        /// <summary>Nhắc người đặt trả bù khi đơn chia tiền còn &lt;= 15 phút trước khi tự hủy (job định kỳ)</summary>
        Task<int> RemindUnpaidSplitBookingsAsync(DateTimeOffset now);
        Task<ApiResponse<object?>> JoinBookingAsync(Guid userId, Guid bookingId);
        Task<ApiResponse<object?>> AddParticipantsAsync(Guid hostId, Guid bookingId, AddBookingParticipantsRequest request);
        Task<ApiResponse<string?>> GetDynamicQrTicketAsync(Guid userId, Guid bookingId);
        Task<ApiResponse<object?>> CancelBookingAsync(Guid bookingId, Guid userId, CancelBookingRequest? request);
        ApiResponse<object> GetCancellationReasons();
        /// <summary>Lý do chủ sân hủy đơn (CancelReasonId) kèm cờ chính đáng / tự nhập</summary>
        ApiResponse<object> GetOwnerCancellationReasons();
        /// <summary>Xem trước mức hoàn tiền nếu người đặt hủy đơn ngay lúc này</summary>
        Task<ApiResponse<object?>> GetCancelPreviewAsync(Guid bookingId, Guid userId);
        Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetMyBookingsAsync(Guid userId, string? status);
        Task<ApiResponse<IEnumerable<BookingSummaryResponse>>> GetUpcomingBookingsAsync(Guid userId);
        Task<ApiResponse<BookingDetailResponse?>> GetBookingDetailAsync(Guid userId, Guid bookingId, bool asOwner = false);

        // Role CourtOwner
        Task<ApiResponse<OwnerBookingListResponse>> GetOwnerBookingsAsync(Guid ownerId, OwnerBookingFilterRequest filter);
        Task<ApiResponse<object?>> CreateWalkInBookingAsync(Guid ownerId, CreateWalkInBookingRequest request);
        Task<ApiResponse<object?>> OwnerCancelBookingAsync(Guid ownerId, Guid bookingId, OwnerCancelBookingRequest? request);
        Task<ApiResponse<object?>> OwnerManualCheckInAsync(Guid ownerId, Guid bookingId, OwnerManualCheckInRequest? request);
        Task<ApiResponse<object?>> OwnerEndSessionAsync(Guid ownerId, Guid bookingId);

        // Role Admin
        Task<ApiResponse<AdminBookingListResponse>> GetAdminBookingsAsync(AdminBookingFilterRequest filter);
        Task<ApiResponse<BookingDetailResponse?>> GetAdminBookingDetailAsync(Guid bookingId);
        Task<ApiResponse<AdminBookingStatisticsResponse>> GetAdminBookingStatisticsAsync(AdminBookingStatisticsFilterRequest filter);
        Task<ApiResponse<object?>> AdminCancelBookingAsync(Guid adminId, Guid bookingId, AdminCancelBookingRequest? request);
    }
}