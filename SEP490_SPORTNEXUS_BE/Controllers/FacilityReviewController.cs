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
        /// Kiểm tra user hiện tại có được đánh giá sân không (đã check-in, chưa đánh giá, không phải chủ sân)
        /// </summary>
        [HttpGet("eligibility/{facilityId:guid}")]
        [Authorize]
        public async Task<IActionResult> CheckEligibility(Guid facilityId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CheckEligibilityAsync(userId.Value, facilityId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tạo đánh giá sân (1-5 sao, nội dung tối đa 1000 ký tự). Mỗi user chỉ có 1 đánh giá cho mỗi sân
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
        /// Sửa đánh giá của chính mình (gửi field nào thì sửa field đó)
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
