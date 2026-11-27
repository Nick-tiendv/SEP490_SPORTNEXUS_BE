using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface IAdminNotificationService
    {
        Task<ApiResponse<BroadcastResponse?>> CreateBroadcastAsync(Guid adminId, CreateBroadcastRequest request);
        Task<ApiResponse<PagedResponse<BroadcastResponse>?>> GetBroadcastsAsync(BroadcastFilterRequest filter);
        Task<ApiResponse<BroadcastResponse?>> GetBroadcastAsync(Guid broadcastId);
        /// <summary>Sửa đợt đang hẹn giờ (chưa gửi); scheduledAt bỏ trống = gửi ngay</summary>
        Task<ApiResponse<BroadcastResponse?>> UpdateBroadcastAsync(Guid adminId, Guid broadcastId, CreateBroadcastRequest request);
        /// <summary>Hủy đợt hẹn giờ chưa gửi, hoặc thu hồi đợt đã gửi (ẩn khỏi hộp thư người nhận)</summary>
        Task<ApiResponse<object?>> CancelOrRecallAsync(Guid broadcastId, Guid? adminId = null);
        Task<ApiResponse<AdminNotificationStatisticsResponse?>> GetStatisticsAsync(int days);

        /// <summary>Gửi các đợt hẹn giờ đã tới giờ (job nền gọi định kỳ). Trả về số đợt đã gửi</summary>
        Task<int> DispatchDueBroadcastsAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    }
}
