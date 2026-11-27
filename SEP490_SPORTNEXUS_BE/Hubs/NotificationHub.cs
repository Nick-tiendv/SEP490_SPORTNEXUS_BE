using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Hubs
{
    /// <summary>
    /// Kênh thông báo realtime: /hubs/notifications (đăng nhập bằng JWT, trình duyệt truyền ?access_token=...).
    /// Sự kiện server gửi xuống client:
    /// - "notificationReceived" (NotificationResponse): có thông báo mới
    /// - "unreadCountChanged" (int): số thông báo chưa đọc thay đổi
    /// - "notificationRemoved" (NotificationRemovedResponse { id, broadcastId, unreadCount }): Admin thu hồi thông báo, xóa khỏi danh sách
    /// Người dùng được xác định bằng claim NameIdentifier, nên server gửi theo userId (mọi thiết bị đang mở đều nhận).
    /// </summary>
    [Authorize]
    public class NotificationHub : Hub
    {
        public const string NotificationReceived = "notificationReceived";
        public const string UnreadCountChanged = "unreadCountChanged";
        public const string NotificationRemoved = "notificationRemoved";

        private readonly INotificationService _notificationService;

        public NotificationHub(INotificationService notificationService)
        {
            _notificationService = notificationService;
        }

        /// <summary>Vừa kết nối thì gửi ngay số chưa đọc hiện tại để client hiện chấm đỏ</summary>
        public override async Task OnConnectedAsync()
        {
            var idClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (Guid.TryParse(idClaim, out var userId))
            {
                var res = await _notificationService.GetUnreadCountAsync(userId);
                await Clients.Caller.SendAsync(UnreadCountChanged, res.Data?.Total ?? 0);
            }
            await base.OnConnectedAsync();
        }
    }
}
