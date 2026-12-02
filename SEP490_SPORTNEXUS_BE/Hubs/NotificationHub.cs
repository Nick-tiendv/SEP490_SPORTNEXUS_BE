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
    /// - "courtSlotsChanged" ({ facilityId, courtIds, dates, byUserId }): ca sân của cơ sở đang theo dõi vừa được đặt / trả lại / bảo trì / thêm / xóa.
    ///   byUserId = người gây ra thay đổi (null nếu do job nền): trùng userId của mình thì chỉ tải lại, không báo "ca đã có người đặt".
    ///   Client gọi WatchFacility(facilityId) khi mở lịch sân của 1 cơ sở (vd màn tạo kèo LFG sau khi bấm Áp dụng bộ lọc), UnwatchFacility khi rời
    /// - "statusChanged" ({ type, id, status }): bản ghi đang theo dõi vừa đổi trạng thái (Booking, BookingParticipant, LfgCard, LfgParticipant,
    ///   Tournament, TournamentParticipant, ProductOrder, Transaction...). status = null khi chỉ bản ghi con đổi (vd 1 người góp tiền xong).
    ///   Client gọi WatchEntity(type, id) khi mở trang chi tiết / danh sách, UnwatchEntity khi rời; nhận sự kiện thì tải lại bản ghi đó
    /// Người dùng được xác định bằng claim NameIdentifier, nên server gửi theo userId (mọi thiết bị đang mở đều nhận).
    /// </summary>
    [Authorize]
    public class NotificationHub : Hub
    {
        public const string NotificationReceived = "notificationReceived";
        public const string UnreadCountChanged = "unreadCountChanged";
        public const string NotificationRemoved = "notificationRemoved";
        public const string CourtSlotsChanged = "courtSlotsChanged";
        public const string StatusChanged = "statusChanged";

        public static string FacilityGroup(Guid facilityId) => $"facility-slots:{facilityId:N}";
        public static string EntityGroup(string type, Guid id) => $"entity:{type.ToLowerInvariant()}:{id:N}";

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

        /// <summary>Theo dõi lịch sân của 1 cơ sở: nhận "courtSlotsChanged" khi ca của cơ sở thay đổi (tối đa vài cơ sở cùng lúc tùy FE)</summary>
        public Task WatchFacility(Guid facilityId) => Groups.AddToGroupAsync(Context.ConnectionId, FacilityGroup(facilityId));

        /// <summary>Thôi theo dõi lịch sân của cơ sở (đổi bộ lọc / rời màn)</summary>
        public Task UnwatchFacility(Guid facilityId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, FacilityGroup(facilityId));

        /// <summary>Theo dõi trạng thái 1 bản ghi (type: Booking, LfgCard, Tournament, ProductOrder..., không phân biệt hoa thường): nhận "statusChanged" khi nó đổi</summary>
        public Task WatchEntity(string type, Guid id) => Groups.AddToGroupAsync(Context.ConnectionId, EntityGroup(type, id));

        /// <summary>Thôi theo dõi bản ghi</summary>
        public Task UnwatchEntity(string type, Guid id) => Groups.RemoveFromGroupAsync(Context.ConnectionId, EntityGroup(type, id));
    }
}
