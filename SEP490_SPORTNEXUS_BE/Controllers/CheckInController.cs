using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SEP490_SPORTNEXUS_BE.Services.Helpers;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/checkin")]
    [ApiController]
    public class CheckInController : ControllerBase
    {
        private readonly ICheckInService _service;
        public CheckInController(ICheckInService service) { _service = service; }

        /// <summary>
        /// Chủ sân quét QR vé (đặt sân / kèo LFG / giải đấu). Gửi trong body: { facilityId, qrCode }.
        /// [Tạm giữ để tương thích] vẫn nhận ?facilityId=&amp;qrCode= trên query, sẽ bỏ khi FE chuyển xong (mã QR trên URL dễ lọt vào log)
        /// </summary>
        [HttpPost("scan")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> ScanQr([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ScanQrRequest? body, [FromQuery] Guid? facilityId, [FromQuery] string? qrCode)
        {
            var ownerIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(ownerIdStr, out var ownerId)) return Unauthorized();
            var res = await _service.ScanQrCodeAsync(ownerId, body?.FacilityId ?? facilityId ?? Guid.Empty, body?.QrCode ?? qrCode ?? "");
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ sân bấm "Kiểm tra" mã QR (quét hoặc nhập tay): KHÔNG check-in, chỉ trả chủ vé (họ tên, ảnh), thông tin vé và
        /// canCheckIn / reason. Body giống /scan: { facilityId, qrCode }. Đối chiếu xong bấm "Check-in" thì gọi POST /scan với cùng mã
        /// (mã động đổi mỗi 30 giây, hợp lệ khoảng 60 giây: quá hạn thì người chơi mở lại vé)
        /// </summary>
        [HttpPost("preview")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> PreviewQr([FromBody] ScanQrRequest body)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.PreviewQrCodeAsync(ownerId, body?.FacilityId ?? Guid.Empty, body?.QrCode ?? "");
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ sân quét lại mã QR vé (đặt sân / kèo LFG) khi khách rời sân: check-out cả ca, ghi giờ ra thực tế và phụ phí chơi lố
        /// (thu tại quầy, không trừ ví). Body giống /scan: { facilityId, qrCode }. Quét được từ giờ chơi tới hết khoảng cho phép sau giờ hết ca
        /// </summary>
        [HttpPost("check-out")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> CheckOut([FromBody] ScanQrRequest body)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.ScanCheckOutAsync(ownerId, body?.FacilityId ?? Guid.Empty, body?.QrCode ?? "");
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Khách không quét check-out: chủ sân ghi nhận giờ ra thực tế (sau giờ hết ca, trong hạn Admin cấu hình) để tính phụ phí chơi lố.
        /// Ca đã quét QR check-out thì không sửa được
        /// </summary>
        [HttpPost("bookings/{bookingId:guid}/overtime")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> RecordOvertime(Guid bookingId, [FromBody] RecordOvertimeRequest body)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var ownerId)) return Unauthorized();
            var res = await _service.RecordOvertimeAsync(ownerId, bookingId, body?.ActualEndAt ?? default);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch sử check-in của tôi (vé đặt sân, kèo LFG, giải đấu), mới nhất trước. type: BOOKING | LFG | TOURNAMENT (bỏ trống = tất cả)</summary>
        [HttpGet("history")]
        [Authorize]
        public async Task<IActionResult> GetMyHistory([FromQuery] string? type, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyHistoryAsync(userId, type, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Mọi vé QR của tôi (đặt sân, kèo LFG, giải đấu), sắp theo giờ chơi. Gồm cả vé đã check-in / hết hạn / bị hủy,
        /// FE chia nhóm theo status: ACTIVE | PENDING_PAYMENT | CHECKED_IN | EXPIRED | CANCELLED
        /// </summary>
        [HttpGet("my-tickets")]
        [Authorize]
        public async Task<IActionResult> GetMyTickets()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyTicketsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }
    }

    [Route("api/v1/reviews")]
    [ApiController]
    public class ReviewController : ControllerBase
    {
        private readonly ICheckInService _service;
        private readonly IFacilityReviewService _reviewService;
        public ReviewController(ICheckInService service, IFacilityReviewService reviewService) { _service = service; _reviewService = reviewService; }

        /// <summary>
        /// Đánh giá thái độ (Fair Play) người cùng trận. Đánh giá 1-2 sao bắt buộc reasonId (GET /fair-play/reasons); reasonId = 4 (Khác) bắt buộc comment.
        /// Điểm được cộng / trừ khi hết hạn đánh giá của trận
        /// </summary>
        [HttpPost("fair-play")]
        [Authorize]
        public async Task<IActionResult> RateFairPlay([FromBody] RateFairPlayDto dto)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.RateFairPlayAsync(userId, dto.RevieweeId, dto.ContextId, dto.Score, dto.Comment, dto.ReasonId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách lý do cho đánh giá Fair Play 1-2 sao (id + tên)</summary>
        [HttpGet("fair-play/reasons")]
        [AllowAnonymous]
        public IActionResult GetFairPlayReasons() => Ok(new ApiResponse<object>
        {
            StatusCode = 200, Message = "Success",
            Data = FairPlayRules.ReviewReasons.Select(r => new { id = r.Key, name = r.Value }).ToList()
        });

        /// <summary>
        /// [Giữ để tương thích] Tạo đánh giá sân. Nên dùng POST /api/v1/facility-reviews. Cần truyền 1 trong bookingId / lfgCardId / tournamentId (facilityId bỏ qua)
        /// </summary>
        [HttpPost("facility")]
        [Authorize]
        public async Task<IActionResult> RateFacility([FromBody] RateFacilityDto dto)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _reviewService.CreateAsync(userId, new CreateFacilityReviewRequest { BookingId = dto.BookingId, LfgCardId = dto.LfgCardId, TournamentId = dto.TournamentId, Rating = dto.Rating, Comment = dto.Comment });
            return StatusCode(res.StatusCode, res);
        }
    }

    public class RateFairPlayDto { public Guid RevieweeId { get; set; } public Guid ContextId { get; set; } public int Score { get; set; } public string? Comment { get; set; } /** Bắt buộc khi Score 1-2: 1 Bỏ về giữa chừng, 2 Chửi thề, 3 Cố ý phạm lỗi, 4 Khác */ public int? ReasonId { get; set; } }
    public class ScanQrRequest { public Guid FacilityId { get; set; } public string? QrCode { get; set; } }
    /// <summary>Giờ khách thực sự rời sân (ISO 8601, có múi giờ, vd 2026-12-14T21:25:00+07:00)</summary>
    public class RecordOvertimeRequest { public DateTimeOffset? ActualEndAt { get; set; } }
    public class RateFacilityDto { public Guid FacilityId { get; set; } public Guid? BookingId { get; set; } public Guid? LfgCardId { get; set; } public Guid? TournamentId { get; set; } public int Rating { get; set; } public string? Comment { get; set; } }
}