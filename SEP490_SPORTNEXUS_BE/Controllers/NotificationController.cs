using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>
    /// Thông báo của người dùng đang đăng nhập (Player / Owner / Admin dùng chung)
    /// </summary>
    [Route("api/v1/notifications")]
    [ApiController]
    [Authorize]
    public class NotificationController : ControllerBase
    {
        private readonly INotificationService _service;
        private readonly IDeviceTokenService _deviceTokens;

        public NotificationController(INotificationService service, IDeviceTokenService deviceTokens)
        {
            _service = service;
            _deviceTokens = deviceTokens;
        }

        /// <summary>
        /// Thông báo của tôi (mới nhất trước). Lọc: type (BOOKING | LFG | TEAM | TOURNAMENT | REVIEW | COMMUNITY | WALLET | REPORT | SYSTEM),
        /// unreadOnly. Mỗi thông báo có referenceType + referenceId để FE mở đúng màn hình
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetMyNotifications([FromQuery] NotificationFilterRequest filter)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetMyNotificationsAsync(userId.Value, filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Số thông báo chưa đọc (tổng và theo từng nhóm) - dùng cho chấm đỏ trên chuông
        /// </summary>
        /// <summary>
        /// Đăng ký token FCM của thiết bị để nhận push khi app chạy nền / đã tắt. Gọi sau khi đăng nhập và mỗi khi FCM cấp token mới
        /// </summary>
        [HttpPost("devices")]
        public async Task<IActionResult> RegisterDevice([FromBody] RegisterDeviceTokenRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _deviceTokens.RegisterAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hủy nhận push trên thiết bị (hoặc gửi deviceToken khi gọi POST /api/auth/logout)</summary>
        [HttpDelete("devices")]
        public async Task<IActionResult> UnregisterDevice([FromBody] UnregisterDeviceTokenRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _deviceTokens.UnregisterAsync(userId, request?.Token);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("unread-count")]
        public async Task<IActionResult> GetUnreadCount()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetUnreadCountAsync(userId.Value);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đánh dấu một thông báo của tôi là đã đọc
        /// </summary>
        [HttpPut("{id:guid}/read")]
        public async Task<IActionResult> MarkRead(Guid id)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.MarkAsReadAsync(userId.Value, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đánh dấu tất cả thông báo là đã đọc (truyền type để chỉ đánh dấu một nhóm)
        /// </summary>
        [HttpPut("read-all")]
        public async Task<IActionResult> MarkAllRead([FromQuery] string? type)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.MarkAllAsReadAsync(userId.Value, type);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa một thông báo của tôi
        /// </summary>
        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeleteAsync(userId.Value, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa tất cả thông báo đã đọc
        /// </summary>
        [HttpDelete]
        public async Task<IActionResult> DeleteAllRead()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeleteAllReadAsync(userId.Value);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Cài đặt nhận thông báo: nhóm nào đang bật / tắt (BOOKING, WALLET, REPORT, SYSTEM luôn bật)
        /// </summary>
        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings()
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetSettingsAsync(userId.Value);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Cập nhật cài đặt: truyền danh sách nhóm muốn tắt (thay toàn bộ cài đặt cũ; gửi [] để bật lại tất cả)
        /// </summary>
        [HttpPut("settings")]
        public async Task<IActionResult> UpdateSettings([FromBody] UpdateNotificationSettingsRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateSettingsAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
