using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface ICheckInService
    {
        Task<ApiResponse<object?>> ScanQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode);
        /// <summary>Kiểm tra mã QR (không check-in): trả chủ vé, thông tin vé và có check-in được không (canCheckIn, reason)</summary>
        Task<ApiResponse<object?>> PreviewQrCodeAsync(Guid ownerId, Guid facilityId, string qrCode);
        Task<ApiResponse<object?>> RateFairPlayAsync(Guid reviewerId, Guid revieweeId, Guid contextId, int score, string comment, int? reasonId = null);
        Task<ApiResponse<PagedResponse<CheckInHistoryItemResponse>?>> GetMyHistoryAsync(Guid userId, string? type, int page, int pageSize);
        /// <summary>Mọi vé QR của người chơi (cả vé đã check-in / hết hạn / bị hủy), sắp theo giờ chơi</summary>
        Task<ApiResponse<List<MyTicketResponse>?>> GetMyTicketsAsync(Guid userId);
        /// <summary>Chủ sân quét lại mã QR vé (đặt sân / kèo) khi khách rời sân: check-out cả ca, ghi giờ ra và phụ phí chơi lố</summary>
        Task<ApiResponse<object?>> ScanCheckOutAsync(Guid ownerId, Guid facilityId, string qrCode);
        /// <summary>Khách không quét check-out: chủ sân ghi nhận giờ ra thực tế (sau giờ hết ca) để tính phụ phí chơi lố</summary>
        Task<ApiResponse<object?>> RecordOvertimeAsync(Guid ownerId, Guid bookingId, DateTimeOffset actualEndAt);
        Task<int> AutoCheckOutAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}