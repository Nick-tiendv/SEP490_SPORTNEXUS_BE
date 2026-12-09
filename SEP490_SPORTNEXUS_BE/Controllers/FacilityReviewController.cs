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
    /// Đánh giá cơ sở thể thao (Player). Danh sách review công khai của 1 sân: GET /api/v1/facilities/{facilityId}/reviews
    /// </summary>
    [Route("api/v1/facility-reviews")]
    [ApiController]
    public class FacilityReviewController : ControllerBase
    {
        private readonly IFacilityReviewService _service;

        public FacilityReviewController(IFacilityReviewService service)
        {
            _service = service;
        }

        /// <summary>
        /// Kiểm tra user hiện tại có được đánh giá 1 lượt chơi không (đã check-in và check-out, lượt chơi chưa đánh giá, không phải chủ sân).
        /// Truyền đúng 1 trong 3: ?bookingId= | ?lfgCardId= | ?tournamentId=
        /// </summary>
        [HttpGet("eligibility")]
        [Authorize]
        public async Task<IActionResult> CheckEligibility([FromQuery] FacilityReviewTargetRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CheckEligibilityAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tạo đánh giá sân cho 1 lượt chơi đã check-out (1-5 sao, nội dung tối đa 1000 ký tự). Body truyền đúng 1 trong bookingId / lfgCardId / tournamentId;
        /// mỗi lượt chơi chỉ được đánh giá 1 lần
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create([FromBody] CreateFacilityReviewRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CreateAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Danh sách đánh giá của tôi (có phân trang)
        /// </summary>
        [HttpGet("my-reviews")]
        [Authorize]
        public async Task<IActionResult> GetMyReviews([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetMyReviewsAsync(userId.Value, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem chi tiết 1 đánh giá
        /// </summary>
        [HttpGet("{reviewId:guid}")]
        public async Task<IActionResult> GetById(Guid reviewId)
        {
            var res = await _service.GetByIdAsync(reviewId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa đánh giá của chính mình (gửi field nào thì sửa field đó). Chỉ được sửa 1 lần, trong 48 giờ từ lúc đánh giá
        /// </summary>
        [HttpPut("{reviewId:guid}")]
        [Authorize]
        public async Task<IActionResult> Update(Guid reviewId, [FromBody] UpdateFacilityReviewRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateAsync(userId.Value, reviewId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa đánh giá (chủ review hoặc Admin gỡ đánh giá vi phạm)
        /// </summary>
        [HttpDelete("{reviewId:guid}")]
        [Authorize]
        public async Task<IActionResult> Delete(Guid reviewId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeleteAsync(userId.Value, reviewId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
