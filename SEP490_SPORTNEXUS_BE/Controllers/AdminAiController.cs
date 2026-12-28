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
    /// Admin quản lý trợ lý AI: nội dung dùng để trả lời, hỏi thử, câu hỏi cần xem lại, thống kê.
    /// Bật / tắt trợ lý, số câu mỗi phút, số kết quả gợi ý nằm trong cấu hình hệ thống (nhóm AI)
    /// </summary>
    [Route("api/v1/admin/ai")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminAiController : ControllerBase
    {
        private readonly IAiKnowledgeService _service;
        private readonly IAiAssistantService _assistant;

        public AdminAiController(IAiKnowledgeService service, IAiAssistantService assistant)
        {
            _service = service;
            _assistant = assistant;
        }

        private bool TryAdminId(out Guid id) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out id);

        /// <summary>Danh sách nội dung. kind: KNOWLEDGE | ANSWER | GREETING | SUGGESTION, bỏ trống = tất cả</summary>
        [HttpGet("entries")]
        public async Task<IActionResult> GetEntries([FromQuery] string? kind)
        {
            var res = await _service.GetEntriesAsync(kind);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thêm nội dung: { kind, title, content, isActive, displayOrder }</summary>
        [HttpPost("entries")]
        public async Task<IActionResult> CreateEntry([FromBody] AiKnowledgeEntryRequest? request)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.CreateEntryAsync(adminId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Sửa nội dung (gửi đủ title và content), bật / tắt bằng isActive</summary>
        [HttpPut("entries/{id:guid}")]
        public async Task<IActionResult> UpdateEntry(Guid id, [FromBody] AiKnowledgeEntryRequest? request)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.UpdateEntryAsync(adminId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa nội dung (lời chào không xóa được, chỉ tắt)</summary>
        [HttpDelete("entries/{id:guid}")]
        public async Task<IActionResult> DeleteEntry(Guid id)
        {
            if (!TryAdminId(out var adminId)) return Unauthorized();
            var res = await _service.DeleteEntryAsync(adminId, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các biến chèn được vào nội dung dạng {{name}}, kèm giá trị đang áp dụng</summary>
        [HttpGet("placeholders")]
        public IActionResult GetPlaceholders()
        {
            var res = _service.GetPlaceholders();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hỏi thử với nội dung đang bật: { message }. Không lưu vào lịch sử, dùng được cả khi đang tắt trợ lý</summary>
        [HttpPost("test")]
        public async Task<IActionResult> Test([FromBody] AiTestRequest? request)
        {
            var res = await _assistant.TestAsync(request?.Message);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Câu hỏi trợ lý chưa trả lời được hoặc bị chê. type: UNANSWERED | DISLIKED; reviewed = true: đã xử lý; pageSize tối đa 100</summary>
        [HttpGet("questions")]
        public async Task<IActionResult> GetQuestions([FromQuery] string? type, [FromQuery] bool reviewed = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetQuestionsAsync(type, reviewed, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Đánh dấu đã xử lý / đưa lại vào danh sách: { reviewed }</summary>
        [HttpPut("questions/{messageId:guid}/review")]
        public async Task<IActionResult> ReviewQuestion(Guid messageId, [FromBody] AiQuestionReviewRequest? request)
        {
            var res = await _service.ReviewQuestionAsync(messageId, request?.Reviewed ?? true);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Thống kê theo ngày Việt Nam (yyyy-MM-dd), bỏ trống = 30 ngày gần nhất</summary>
        [HttpGet("stats")]
        public async Task<IActionResult> GetStats([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var res = await _service.GetStatsAsync(from, to);
            return StatusCode(res.StatusCode, res);
        }
    }
}
