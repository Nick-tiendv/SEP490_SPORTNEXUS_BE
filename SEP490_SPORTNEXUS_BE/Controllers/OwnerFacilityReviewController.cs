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
    /// Chủ sân quản lý đánh giá các cơ sở của mình: xem, thống kê, phản hồi
    /// </summary>
    [Route("api/v1/owner/facility-reviews")]
    [ApiController]
    [Authorize(Roles = "Owner")]
    public class OwnerFacilityReviewController : ControllerBase
    {
        private readonly IOwnerFacilityReviewService _service;

        public OwnerFacilityReviewController(IOwnerFacilityReviewService service)
        {
            _service = service;
        }

        /// <summary>
        /// Danh sách đánh giá của các cơ sở tôi sở hữu. Lọc: facilityId, rating (1-5), replied (true/false); có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetReviews([FromQuery] OwnerReviewFilterRequest filter)
        {
            var ownerId = GetCurrentUserId();
            if (!ownerId.HasValue) return Unauthorized();

            var res = await _service.GetReviewsAsync(ownerId.Value, filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê đánh giá: điểm trung bình, phân bố số sao, tỷ lệ đã phản hồi, review mới 30 ngày, chi tiết từng cơ sở
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics([FromQuery] Guid? facilityId)
        {
            var ownerId = GetCurrentUserId();
            if (!ownerId.HasValue) return Unauthorized();

            var res = await _service.GetStatisticsAsync(ownerId.Value, facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Phản hồi một đánh giá (mỗi đánh giá chỉ có 1 phản hồi)
        /// </summary>
        [HttpPost("{reviewId:guid}/reply")]
        public async Task<IActionResult> Reply(Guid reviewId, [FromBody] ReplyFacilityReviewRequest request)
        {
            var ownerId = GetCurrentUserId();
            if (!ownerId.HasValue) return Unauthorized();

            var res = await _service.ReplyAsync(ownerId.Value, reviewId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa phản hồi đã gửi
        /// </summary>
        [HttpPut("{reviewId:guid}/reply")]
        public async Task<IActionResult> UpdateReply(Guid reviewId, [FromBody] ReplyFacilityReviewRequest request)
        {
            var ownerId = GetCurrentUserId();
            if (!ownerId.HasValue) return Unauthorized();

            var res = await _service.UpdateReplyAsync(ownerId.Value, reviewId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa phản hồi (không xóa được đánh giá của khách)
        /// </summary>
        [HttpDelete("{reviewId:guid}/reply")]
        public async Task<IActionResult> DeleteReply(Guid reviewId)
        {
            var ownerId = GetCurrentUserId();
            if (!ownerId.HasValue) return Unauthorized();

            var res = await _service.DeleteReplyAsync(ownerId.Value, reviewId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
