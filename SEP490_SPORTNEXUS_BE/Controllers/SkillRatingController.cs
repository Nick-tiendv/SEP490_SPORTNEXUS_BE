using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Khảo sát toàn diện (Elo khởi đầu) và đánh giá trình độ người cùng chơi</summary>
    [Route("api/v1/ratings")]
    [ApiController]
    [Authorize]
    public class SkillRatingController : ControllerBase
    {
        private readonly ISkillRatingService _service;
        public SkillRatingController(ISkillRatingService service) { _service = service; }

        private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        /// <summary>Câu hỏi khảo sát toàn diện của 1 môn, khảo sát hiện có và lý do chưa làm lại được (nếu có)</summary>
        [HttpGet("assessments/questions/{sportCategoryId:guid}")]
        public async Task<IActionResult> Form(Guid sportCategoryId)
        {
            var res = await _service.GetFormAsync(UserId, sportCategoryId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Khảo sát gần nhất của tôi theo từng môn</summary>
        [HttpGet("assessments/me")]
        public async Task<IActionResult> Mine()
        {
            var res = await _service.GetMyAssessmentsAsync(UserId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Nộp khảo sát toàn diện: quy ra Elo khởi đầu (1000 - 1600, tối đa 1400 nếu chưa có bằng chứng được duyệt)</summary>
        [HttpPost("assessments/{sportCategoryId:guid}")]
        public async Task<IActionResult> Submit(Guid sportCategoryId, [FromBody] SubmitSkillAssessmentRequest request)
        {
            var res = await _service.SubmitAsync(UserId, sportCategoryId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đánh giá trình độ thật của người cùng chơi (LOWER | ACCURATE | HIGHER) trong 72 giờ sau trận</summary>
        [HttpPost("feedback")]
        public async Task<IActionResult> Feedback([FromBody] SkillFeedbackRequest request)
        {
            var res = await _service.SubmitFeedbackAsync(UserId, request);
            return StatusCode(res.StatusCode, res);
        }
    }

    /// <summary>Admin kiểm soát Elo: duyệt bằng chứng khảo sát, xem hồ sơ bị gắn cờ, phạt khai gian</summary>
    [Route("api/v1/admin/ratings")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminSkillRatingController : ControllerBase
    {
        private readonly ISkillRatingService _service;
        public AdminSkillRatingController(ISkillRatingService service) { _service = service; }

        private Guid AdminId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        /// <summary>Khảo sát theo trạng thái bằng chứng (mặc định PENDING)</summary>
        [HttpGet("assessments")]
        public async Task<IActionResult> Assessments([FromQuery] string? evidenceStatus)
        {
            var res = await _service.GetAssessmentsAsync(evidenceStatus);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Duyệt / từ chối bằng chứng thành tích (duyệt: Elo khởi đầu lên theo điểm khảo sát)</summary>
        [HttpPost("assessments/{assessmentId:guid}/review")]
        public async Task<IActionResult> Review(Guid assessmentId, [FromBody] ReviewSkillAssessmentRequest request)
        {
            var res = await _service.ReviewAssessmentAsync(AdminId, assessmentId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hồ sơ Elo bị gắn cờ nghi khai sai trình độ</summary>
        [HttpGet("flagged")]
        public async Task<IActionResult> Flagged()
        {
            var res = await _service.GetFlaggedAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bỏ cờ: xác nhận trình độ hợp lệ</summary>
        [HttpPost("{ratingId:guid}/clear-flag")]
        public async Task<IActionResult> ClearFlag(Guid ratingId, [FromBody] ClearRatingFlagRequest? request)
        {
            var res = await _service.ClearFlagAsync(AdminId, ratingId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Phạt khai gian: đặt lại Elo (tùy chọn), trừ 20 Fair Play, khóa khảo sát môn này</summary>
        [HttpPost("{ratingId:guid}/penalize")]
        public async Task<IActionResult> Penalize(Guid ratingId, [FromBody] PenalizeSkillRequest request)
        {
            var res = await _service.PenalizeAsync(AdminId, ratingId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
