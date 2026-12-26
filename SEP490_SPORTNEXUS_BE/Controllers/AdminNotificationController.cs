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
    /// Admin gửi thông báo hệ thống (ngay / hẹn giờ), xem lịch sử, thu hồi, thống kê thông báo
    /// </summary>
    [Route("api/v1/admin/notifications")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminNotificationController : ControllerBase
    {
        private readonly IAdminNotificationService _service;

        public AdminNotificationController(IAdminNotificationService service)
        {
            _service = service;
        }

        /// <summary>
        /// Gửi thông báo hệ thống. target: ALL (Player + Owner) | PLAYER | OWNER | USERS (kèm userIds).
        /// Có thể gắn referenceType + referenceId; scheduledAt để hẹn giờ gửi (bỏ trống = gửi ngay)
        /// </summary>
        [HttpPost("broadcast")]
        public async Task<IActionResult> Broadcast([FromBody] CreateBroadcastRequest request)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(idClaim, out var adminId)) return Unauthorized();

            var res = await _service.CreateBroadcastAsync(adminId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch sử các đợt thông báo: số người nhận, số đã đọc, tỷ lệ đọc. Lọc status (SCHEDULED | SENT | CANCELLED | RECALLED),
        /// keyword (tiêu đề / nội dung), target (ALL | EVERYONE | PLAYER | OWNER | USERS), fromDate / toDate (ngày tạo, giờ VN)
        /// </summary>
        [HttpGet("broadcasts")]
        public async Task<IActionResult> GetBroadcasts([FromQuery] BroadcastFilterRequest filter)
        {
            var res = await _service.GetBroadcastsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết một đợt thông báo
        /// </summary>
        [HttpGet("broadcasts/{id:guid}")]
        public async Task<IActionResult> GetBroadcast(Guid id)
        {
            var res = await _service.GetBroadcastAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa đợt đang hẹn giờ (SCHEDULED). Body giống POST broadcast; scheduledAt bỏ trống = gửi ngay sau khi sửa.
        /// Đợt đã gửi / hủy / thu hồi → 400
        /// </summary>
        [HttpPut("broadcasts/{id:guid}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] CreateBroadcastRequest request)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(idClaim, out var adminId)) return Unauthorized();

            var res = await _service.UpdateBroadcastAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hủy đợt hẹn giờ chưa gửi, hoặc thu hồi đợt đã gửi (ẩn khỏi hộp thư của người nhận, app đang mở nhận sự kiện notificationRemoved)
        /// </summary>
        [HttpDelete("broadcasts/{id:guid}")]
        public async Task<IActionResult> CancelOrRecall(Guid id)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var res = await _service.CancelOrRecallAsync(id, Guid.TryParse(idClaim, out var adminId) ? adminId : null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê thông báo trong days ngày gần nhất (mặc định 30): tổng gửi / đã đọc, tỷ lệ đọc theo nhóm, theo ngày
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics([FromQuery] int days = 30)
        {
            var res = await _service.GetStatisticsAsync(days);
            return StatusCode(res.StatusCode, res);
        }
    }
}
