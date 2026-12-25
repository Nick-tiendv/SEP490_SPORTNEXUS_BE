using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    public interface INotificationService
    {
        /// <summary>
        /// Ghi 1 thông báo cho người dùng. type được chuẩn hóa về NotificationTypes;
        /// referenceType / referenceId (xem NotificationReferenceTypes) giúp FE mở đúng màn hình.
        /// matchId: trận đấu được nhắc tới khi referenceId là giải.
        /// Bỏ qua nếu người dùng đã tắt nhóm thông báo này (trừ nhóm bắt buộc).
        /// </summary>
        Task SendAndLogNotificationAsync(Guid userId, string title, string body, string type, string? referenceType = null, Guid? referenceId = null, Guid? matchId = null);

        Task<ApiResponse<PagedResponse<NotificationResponse>?>> GetMyNotificationsAsync(Guid userId, NotificationFilterRequest filter);
        Task<ApiResponse<UnreadCountResponse?>> GetUnreadCountAsync(Guid userId);
        Task<ApiResponse<object?>> MarkAsReadAsync(Guid userId, Guid notificationId);
        Task<ApiResponse<object?>> MarkAllAsReadAsync(Guid userId, string? type);
        Task<ApiResponse<object?>> DeleteAsync(Guid userId, Guid notificationId);
        Task<ApiResponse<object?>> DeleteAllReadAsync(Guid userId);
        Task<ApiResponse<NotificationSettingsResponse?>> GetSettingsAsync(Guid userId);
        Task<ApiResponse<NotificationSettingsResponse?>> UpdateSettingsAsync(Guid userId, UpdateNotificationSettingsRequest request);
    }
}
