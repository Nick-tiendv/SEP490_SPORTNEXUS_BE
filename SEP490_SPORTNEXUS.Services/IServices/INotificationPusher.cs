using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.Services.IServices
{
    /// <summary>
    /// Đẩy thông báo realtime tới client đang kết nối (cài đặt bằng SignalR ở project API).
    /// Lỗi đẩy không được làm hỏng nghiệp vụ: thông báo vẫn nằm trong DB, client lấy lại qua API.
    /// </summary>
    public interface INotificationPusher
    {
        /// <summary>Có thông báo mới cho 1 người (kèm số chưa đọc mới)</summary>
        Task NotificationCreatedAsync(Guid userId, NotificationResponse notification, int unreadCount);

        /// <summary>
        /// Thông báo hệ thống gửi cho nhiều người (client tự gọi lại unread-count). notificationIds: userId → id thông báo của chính người đó;
        /// mỗi người nhận bản có Id = id của mình (đánh dấu đã đọc được), BroadcastId = id đợt
        /// </summary>
        Task NotificationsBroadcastAsync(IReadOnlyDictionary<Guid, Guid> notificationIds, NotificationResponse notification);

        /// <summary>Thông báo của 1 người bị thu hồi (sự kiện notificationRemoved + unreadCountChanged)</summary>
        Task NotificationRemovedAsync(Guid userId, NotificationRemovedResponse removed);

        /// <summary>Số chưa đọc thay đổi (đọc / đọc tất cả / xóa / thu hồi)</summary>
        Task UnreadCountChangedAsync(Guid userId, int unreadCount);
    }
}
