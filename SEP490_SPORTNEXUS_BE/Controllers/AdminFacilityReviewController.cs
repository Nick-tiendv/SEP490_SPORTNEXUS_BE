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
    /// Admin kiểm duyệt đánh giá cơ sở: xem toàn bộ, thống kê, ẩn/hiện đánh giá vi phạm.
    /// Xóa hẳn đánh giá: DELETE /api/v1/facility-reviews/{reviewId}
    /// </summary>
    [Route("api/v1/admin/facility-reviews")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminFacilityReviewController : ControllerBase
    {
        private readonly IAdminFacilityReviewService _service;

        public AdminFacilityReviewController(IAdminFacilityReviewService service)
        {
            _service = service;
        }

        /// <summary>
        /// Danh sách toàn bộ đánh giá. Lọc: facilityId, userId, rating, keyword, fromDate, toDate,
        /// status (all | visible | hidden), replied (true/false); có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetReviews([FromQuery] AdminReviewFilterRequest filter)
        {
            var res = await _service.GetReviewsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê đánh giá toàn hệ thống: tổng / đang hiện / đã ẩn, điểm trung bình, phân bố số sao,
        /// tỷ lệ chủ sân phản hồi, review mới 30 ngày, top 5 cơ sở điểm cao nhất / thấp nhất
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem chi tiết 1 đánh giá (kể cả đã ẩn), kèm thông tin người viết, chủ sân và người ẩn
        /// </summary>
        [HttpGet("{reviewId:guid}")]
        public async Task<IActionResult> GetById(Guid reviewId)
        {
            var res = await _service.GetByIdAsync(reviewId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Ẩn đánh giá vi phạm (bắt buộc nhập lý do). Đánh giá bị ẩn không hiển thị công khai,
        /// không tính vào điểm trung bình và người viết sẽ nhận được thông báo
        /// </summary>
        [HttpPatch("{reviewId:guid}/hide")]
        public async Task<IActionResult> Hide(Guid reviewId, [FromBody] HideFacilityReviewRequest request)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(idClaim, out var adminId)) return Unauthorized();

            var res = await _service.HideAsync(adminId, reviewId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hiển thị lại đánh giá đã ẩn (khi xử lý nhầm hoặc khiếu nại được chấp nhận)
        /// </summary>
        [HttpPatch("{reviewId:guid}/unhide")]
        public async Task<IActionResult> Unhide(Guid reviewId)
        {
            var res = await _service.UnhideAsync(reviewId);
            return StatusCode(res.StatusCode, res);
        }
    }
}
