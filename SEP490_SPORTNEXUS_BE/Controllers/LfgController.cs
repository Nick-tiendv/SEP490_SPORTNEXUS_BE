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
    /// LFG - Ghép kèo: chủ kèo đặt sân và tìm thêm người chơi; người chơi trả phần tiền của mình qua ví
    /// </summary>
    [Route("api/v1/lfgs")]
    [ApiController]
    public class LfgController : ControllerBase
    {
        private readonly ILfgService _service;

        public LfgController(ILfgService service)
        {
            _service = service;
        }

        // ============================== XEM KÈO ==============================

        /// <summary>
        /// Danh sách kèo đang mở (còn suất, chưa tới giờ). Lọc: categoryId, keyword (tên sân / khu vực / mô tả),
        /// lat + lng + radiusKm (gần tôi), fromTime / toTime, skillLevelTag, maxPricePerPerson.
        /// sortBy: soonest (mặc định) | nearest | price_asc | newest. Có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] LfgSearchRequest request)
        {
            var res = await _service.SearchAsync(request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kèo tôi tạo. status: OPEN | FILLED | CANCELLED (bỏ trống = tất cả)
        /// </summary>
        [HttpGet("my-cards")]
        [Authorize]
        public async Task<IActionResult> GetMyCards([FromQuery] string? status)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetMyCardsAsync(userId.Value, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kèo tôi đã tham gia / xin tham gia. status: PENDING | ACCEPTED | REJECTED | LEFT | REMOVED | CANCELLED
        /// </summary>
        [HttpGet("joined")]
        [Authorize]
        public async Task<IActionResult> GetJoined([FromQuery] string? status)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetJoinedCardsAsync(userId.Value, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết kèo: sân, giờ, chủ kèo, người tham gia, số suất còn lại, giá mỗi người.
        /// Chủ kèo thấy thêm người đang chờ duyệt / đã rời
        /// </summary>
        [HttpGet("{cardId:guid}")]
        public async Task<IActionResult> GetDetail(Guid cardId)
        {
            var res = await _service.GetDetailAsync(cardId, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        // ============================== CHỦ KÈO ==============================

        /// <summary>
        /// Tạo kèo: hệ thống đặt ca sân (trừ 100% tiền sân từ ví chủ kèo) rồi mở kèo tìm người.
        /// pricePerPerson bỏ trống = chia đều tiền sân cho (slotsNeeded + chủ kèo)
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create([FromBody] CreateLfgRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CreateAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa kèo: tổng số người cần (không nhỏ hơn số người đã vào), trình độ, mô tả, bật/tắt duyệt
        /// </summary>
        [HttpPut("{cardId:guid}")]
        [Authorize]
        public async Task<IActionResult> Update(Guid cardId, [FromBody] UpdateLfgRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ kèo hủy kèo: hoàn 100% tiền cho người tham gia, hủy đặt sân theo chính sách đặt sân
        /// (hủy trước 24h hoàn tiền sân cho chủ kèo), gửi thông báo
        /// </summary>
        [HttpPost("{cardId:guid}/cancel")]
        [Authorize]
        public async Task<IActionResult> Cancel(Guid cardId, [FromBody] CancelLfgRequest? request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CancelAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Duyệt người chơi đang chờ (kèo bật duyệt): trừ tiền người chơi và cấp vé QR
        /// </summary>
        [HttpPost("{cardId:guid}/participants/{userId:guid}/approve")]
        [Authorize]
        public async Task<IActionResult> Approve(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.ApproveAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Từ chối người chơi đang chờ duyệt
        /// </summary>
        [HttpPost("{cardId:guid}/participants/{userId:guid}/reject")]
        [Authorize]
        public async Task<IActionResult> Reject(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.RejectAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ kèo loại người chơi đã vào kèo (hoàn 100% tiền, mở lại 1 suất)
        /// </summary>
        [HttpDelete("{cardId:guid}/participants/{userId:guid}")]
        [Authorize]
        public async Task<IActionResult> RemoveParticipant(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.RemoveParticipantAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        // ============================== NGƯỜI CHƠI ==============================

        /// <summary>
        /// Nhận 1 suất trong kèo. Kèo không cần duyệt: trừ tiền ngay và có vé QR.
        /// Kèo cần duyệt: gửi yêu cầu, chỉ trừ tiền khi chủ kèo duyệt
        /// </summary>
        [HttpPost("{cardId:guid}/claim")]
        [Authorize]
        public async Task<IActionResult> ClaimSlot(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.ClaimSlotAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Rời kèo (hoàn 100% tiền) hoặc rút yêu cầu đang chờ duyệt. Không được rời trong vòng 2 tiếng trước giờ chơi
        /// </summary>
        [HttpPost("{cardId:guid}/leave")]
        [Authorize]
        public async Task<IActionResult> Leave(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.LeaveAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Vé QR check-in của người tham gia kèo (chủ kèo dùng vé của đơn đặt sân)
        /// </summary>
        [HttpGet("{cardId:guid}/qr-ticket")]
        [Authorize]
        public async Task<IActionResult> GetQrTicket(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetQrTicketAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
