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
    /// Admin quản lý điểm Fair Play (thang 0-100 = trung bình sao x20 + điều chỉnh của Admin / phạt khiếu nại).
    /// Người dưới ngưỡng tối thiểu hoặc bị cấm sẽ không nhận được suất Flash Claim
    /// </summary>
    [Route("api/v1/admin/fair-play")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminFairPlayController : ControllerBase
    {
        private readonly IAdminFairPlayService _service;
        public AdminFairPlayController(IAdminFairPlayService service) { _service = service; }

        private bool TryGetAdminId(out Guid adminId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out adminId);

        [HttpGet("statistics")]
        public async Task<IActionResult> Statistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách người dùng theo điểm. sortBy: score_asc (mặc định) | score_desc | ratings_desc | name; claimBlocked: true/false</summary>
        [HttpGet("users")]
        public async Task<IActionResult> Users([FromQuery] string? keyword, [FromQuery] decimal? maxScore, [FromQuery] bool? claimBlocked,
            [FromQuery] string? sortBy, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetUsersAsync(keyword, maxScore, claimBlocked, sortBy, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chi tiết điểm: các đánh giá nhận được (kể cả đã ẩn) và lịch sử điều chỉnh</summary>
        [HttpGet("users/{userId:guid}")]
        public async Task<IActionResult> UserDetail(Guid userId)
        {
            var res = await _service.GetUserDetailAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Cộng (delta dương) / trừ (delta âm) điểm, bắt buộc lý do; người chơi nhận thông báo</summary>
        [HttpPost("users/{userId:guid}/adjust")]
        public async Task<IActionResult> Adjust(Guid userId, [FromBody] AdjustFairPlayRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.AdjustAsync(adminId, userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Cấm nhận suất Flash Claim (days bỏ trống = vô thời hạn)</summary>
        [HttpPatch("users/{userId:guid}/claim-ban")]
        public async Task<IActionResult> BanClaim(Guid userId, [FromBody] ClaimBanRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetClaimBanAsync(adminId, userId, true, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("users/{userId:guid}/claim-unban")]
        public async Task<IActionResult> UnbanClaim(Guid userId)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetClaimBanAsync(adminId, userId, false, null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách đánh giá để kiểm duyệt. userId: người đánh giá hoặc được đánh giá; maxStars: lọc đánh giá thấp</summary>
        [HttpGet("ratings")]
        public async Task<IActionResult> Ratings([FromQuery] Guid? userId, [FromQuery] int? maxStars, [FromQuery] bool? hidden,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetRatingsAsync(userId, maxStars, hidden, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ẩn đánh giá ác ý (không tính vào điểm), bắt buộc lý do</summary>
        [HttpPatch("ratings/{ratingId:guid}/hide")]
        public async Task<IActionResult> Hide(Guid ratingId, [FromBody] ReasonRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetRatingHiddenAsync(adminId, ratingId, true, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("ratings/{ratingId:guid}/unhide")]
        public async Task<IActionResult> Unhide(Guid ratingId)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetRatingHiddenAsync(adminId, ratingId, false, null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ngưỡng điểm Fair Play tối thiểu để tạo kèo / nhận suất LFG (mặc định 30) và số phút mở check-in trước giờ chơi (mặc định 30)</summary>
        [HttpGet("settings")]
        public async Task<IActionResult> GetSettings()
        {
            var res = await _service.GetSettingsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Body { minClaimScore?, checkInOpenBeforeMinutes? }: trường bỏ trống = giữ nguyên (gửi ít nhất 1 trường)</summary>
        [HttpPut("settings")]
        public async Task<IActionResult> UpdateSettings([FromBody] FairPlaySettingsRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.UpdateSettingsAsync(adminId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
