using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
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

        [HttpPost("scan")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> ScanQr([FromQuery] Guid facilityId, [FromQuery] string qrCode)
        {
            var ownerIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(ownerIdStr, out var ownerId)) return Unauthorized();
            var res = await _service.ScanQrCodeAsync(ownerId, facilityId, qrCode);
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
    }

    [Route("api/v1/reviews")]
    [ApiController]
    public class ReviewController : ControllerBase
    {
        private readonly ICheckInService _service;
        private readonly IFacilityReviewService _reviewService;
        public ReviewController(ICheckInService service, IFacilityReviewService reviewService) { _service = service; _reviewService = reviewService; }

        [HttpPost("fair-play")]
        [Authorize]
        public async Task<IActionResult> RateFairPlay([FromBody] RateFairPlayDto dto)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.RateFairPlayAsync(userId, dto.RevieweeId, dto.ContextId, dto.Score, dto.Comment);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// [Giữ để tương thích] Tạo đánh giá sân. Nên dùng POST /api/v1/facility-reviews
        /// </summary>
        [HttpPost("facility")]
        [Authorize]
        public async Task<IActionResult> RateFacility([FromBody] RateFacilityDto dto)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _reviewService.CreateAsync(userId, new CreateFacilityReviewRequest { FacilityId = dto.FacilityId, Rating = dto.Rating, Comment = dto.Comment });
            return StatusCode(res.StatusCode, res);
        }
    }

    public class RateFairPlayDto { public Guid RevieweeId { get; set; } public Guid ContextId { get; set; } public int Score { get; set; } public string? Comment { get; set; } }
    public class RateFacilityDto { public Guid FacilityId { get; set; } public int Rating { get; set; } public string? Comment { get; set; } }
}