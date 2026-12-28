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

        /// <summary>Lịch sử mọi lần làm khảo sát toàn diện (mới nhất trước), lọc theo môn nếu có</summary>
        [HttpGet("assessments/me/history")]
        public async Task<IActionResult> MyHistory([FromQuery] Guid? sportCategoryId)
        {
            var res = await _service.GetMyAssessmentsAsync(UserId, true, sportCategoryId);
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
        private readonly IUserProfileService _profiles;
        private readonly IRatingService _ratings;
        public AdminSkillRatingController(ISkillRatingService service, IUserProfileService profiles, IRatingService ratings)
        {
            _service = service; _profiles = profiles; _ratings = ratings;
        }

        private Guid AdminId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        /// <summary>
        /// Khảo sát toàn diện theo trạng thái bằng chứng: NONE | PENDING (mặc định) | APPROVED | REJECTED | ALL; lọc theo người / môn.
        /// Phân trang page / pageSize (tối đa 200, mặc định 200); data vẫn là mảng, ít hơn pageSize dòng nghĩa là trang cuối
        /// </summary>
        [HttpGet("assessments")]
        public async Task<IActionResult> Assessments([FromQuery] string? evidenceStatus, [FromQuery] Guid? userId, [FromQuery] Guid? sportCategoryId,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 200)
        {
            var res = await _service.GetAssessmentsAsync(evidenceStatus, userId, sportCategoryId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bộ câu hỏi khảo sát toàn diện (gồm câu đang ẩn). scoringRule: COMMON = câu chung; BADMINTON, ... = câu kỹ thuật của môn; bỏ trống = tất cả</summary>
        [HttpGet("questions")]
        public async Task<IActionResult> Questions([FromQuery] string? scoringRule)
        {
            var res = await _service.GetQuestionsAsync(scoringRule);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thêm câu hỏi (áp dụng cho các lần làm khảo sát từ bây giờ, Elo đã có không đổi)</summary>
        [HttpPost("questions")]
        public async Task<IActionResult> CreateQuestion([FromBody] SkillQuestionRequest request)
        {
            var res = await _service.CreateQuestionAsync(AdminId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sửa câu hỏi (thay toàn bộ nội dung và đáp án)</summary>
        [HttpPut("questions/{questionId:guid}")]
        public async Task<IActionResult> UpdateQuestion(Guid questionId, [FromBody] SkillQuestionRequest request)
        {
            var res = await _service.UpdateQuestionAsync(AdminId, questionId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa câu hỏi (xóa mềm)</summary>
        [HttpDelete("questions/{questionId:guid}")]
        public async Task<IActionResult> DeleteQuestion(Guid questionId)
        {
            var res = await _service.DeleteQuestionAsync(AdminId, questionId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hồ sơ trình độ của 1 người: khảo sát người chơi (thói quen, lịch rảnh), Elo cá nhân / đội, mọi lần khảo sát toàn diện</summary>
        [HttpGet("users/{userId:guid}")]
        public async Task<IActionResult> UserProfile(Guid userId)
        {
            var onboarding = await _profiles.GetOnboardingAsync(userId);
            if (onboarding.StatusCode == 404) return StatusCode(404, onboarding);
            var ratings = await _ratings.GetMyRatingsAsync(userId);
            var assessments = await _service.GetAssessmentsAsync("ALL", userId);
            return Ok(new SEP490_SPORTNEXUS_BE.Services.ResponseModel.ApiResponse<object>
            {
                StatusCode = 200, Message = "Success",
                Data = new { onboarding = onboarding.Data, ratings = ratings.Data, assessments = assessments.Data }
            });
        }

        /// <summary>Duyệt / từ chối bằng chứng thành tích (duyệt: Elo khởi đầu lên theo điểm khảo sát)</summary>
        [HttpPost("assessments/{assessmentId:guid}/review")]
        public async Task<IActionResult> Review(Guid assessmentId, [FromBody] ReviewSkillAssessmentRequest request)
        {
            var res = await _service.ReviewAssessmentAsync(AdminId, assessmentId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách Elo người chơi / đội (Elo cao trước). search: tên, email hoặc tên đội; ownerType: USER | TEAM; pageSize tối đa 100</summary>
        [HttpGet]
        public async Task<IActionResult> Ratings([FromQuery] string? search, [FromQuery] Guid? sportCategoryId, [FromQuery] string? ownerType,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetRatingsAsync(search, sportCategoryId, ownerType, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lịch sử thay đổi của 1 Elo (trận giải, nhận xét trình độ, Admin, khảo sát), mới nhất trước</summary>
        [HttpGet("{ratingId:guid}/history")]
        public async Task<IActionResult> History(Guid ratingId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetRatingHistoryAsync(ratingId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đặt lại Elo của 1 người chơi / đội: { rating, reason }. Không phải phạt (không trừ Fair Play); người chơi nhận thông báo</summary>
        [HttpPut("{ratingId:guid}")]
        public async Task<IActionResult> SetRating(Guid ratingId, [FromBody] SetRatingRequest? request)
        {
            var res = await _service.SetRatingAsync(AdminId, ratingId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hồ sơ Elo bị gắn cờ nghi khai sai trình độ; lọc theo môn, phân trang page / pageSize (tối đa 200)</summary>
        [HttpGet("flagged")]
        public async Task<IActionResult> Flagged([FromQuery] Guid? sportCategoryId, [FromQuery] int page = 1, [FromQuery] int pageSize = 200)
        {
            var res = await _service.GetFlaggedAsync(sportCategoryId, page, pageSize);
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

        /// <summary>Gỡ phạt khai gian (phạt nhầm): mở lại khảo sát, cộng lại Fair Play đã trừ, restoreRating = true trả Elo về trước khi phạt</summary>
        [HttpPost("{ratingId:guid}/revoke-penalty")]
        public async Task<IActionResult> RevokePenalty(Guid ratingId, [FromBody] RevokeSkillPenaltyRequest request)
        {
            var res = await _service.RevokePenaltyAsync(AdminId, ratingId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
