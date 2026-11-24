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
    /// Quy trình khiếu nại kết quả trận giải đấu (khiếu nại tạo qua POST /api/v1/reports với TargetType = MATCH):
    /// trọng tài gửi biên bản → Ban tổ chức chốt quyết định → người khiếu nại chuyển Admin nếu không đồng ý
    /// (Admin đóng qua POST /api/v1/reports/admin/{id}/resolve). Elo của trận chờ tới khi khiếu nại đóng
    /// </summary>
    [Route("api/v1/match-complaints")]
    [ApiController]
    [Authorize]
    public class MatchComplaintController : ControllerBase
    {
        private readonly IReportService _service;
        public MatchComplaintController(IReportService service) { _service = service; }

        private Guid? CurrentUserId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        /// <summary>Trọng tài được phân công cho trận gửi / cập nhật biên bản xác nhận sự việc, thẻ phạt</summary>
        [HttpPost("{id:guid}/referee-note")]
        public async Task<IActionResult> RefereeNote(Guid id, [FromBody] MatchRefereeNoteRequest request)
        {
            var userId = CurrentUserId();
            if (userId == null) return Unauthorized();
            var res = await _service.SubmitRefereeNoteAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Ban tổ chức chốt quyết định: Decision = ACCEPT | REJECT, Note bắt buộc</summary>
        [HttpPost("{id:guid}/decide")]
        public async Task<IActionResult> Decide(Guid id, [FromBody] MatchComplaintDecisionRequest request)
        {
            var userId = CurrentUserId();
            if (userId == null) return Unauthorized();
            var res = await _service.DecideMatchComplaintAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người khiếu nại yêu cầu Admin phân xử: trong 24 giờ sau khi Ban tổ chức ra quyết định, hoặc khi Ban tổ chức không xử lý quá 24 giờ
        /// </summary>
        [HttpPost("{id:guid}/escalate")]
        public async Task<IActionResult> Escalate(Guid id, [FromBody] EscalateMatchComplaintRequest request)
        {
            var userId = CurrentUserId();
            if (userId == null) return Unauthorized();
            var res = await _service.EscalateMatchComplaintAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}
