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
    /// Trợ lý AI (Google Gemini): hỏi bằng tiếng Việt tự nhiên để tìm sân trống, tìm kèo ghép,
    /// hoặc hỏi cách dùng ứng dụng. Gợi ý sân / kèo là dữ liệu thật của hệ thống
    /// </summary>
    [Route("api/v1/ai")]
    [ApiController]
    [Authorize]
    public class AiAssistantController : ControllerBase
    {
        private readonly IAiAssistantService _service;
        public AiAssistantController(IAiAssistantService service) { _service = service; }

        private bool TryGetUserId(out Guid userId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

        /// <summary>
        /// Gửi câu hỏi. sessionId bỏ trống = tạo cuộc trò chuyện mới (lấy sessionId trong kết quả để hỏi tiếp).
        /// Kết quả có reply.facilities (sân còn ca trống, dùng courtSlotId để đặt) và reply.lfgCards (kèo còn suất)
        /// </summary>
        [HttpPost("chat")]
        public async Task<IActionResult> Chat([FromBody] AiChatRequest request)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.ChatAsync(userId, request?.SessionId, request!);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Tạo cuộc trò chuyện trống. Đã có cuộc trò chuyện trống (chưa có tin nhắn) thì trả lại cuộc đó (200) thay vì tạo thêm</summary>
        [HttpPost("sessions")]
        public async Task<IActionResult> CreateSession()
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.CreateSessionAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Danh sách cuộc trò chuyện của tôi (mới nhất trước, kèm tin nhắn cuối).
        /// page / pageSize (1-50) không bắt buộc: bỏ trống = trả hết; trả ít hơn pageSize = đã hết
        /// </summary>
        [HttpGet("sessions")]
        public async Task<IActionResult> GetSessions([FromQuery] int? page, [FromQuery] int? pageSize)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.GetSessionsAsync(userId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tin nhắn của một cuộc trò chuyện (cũ trước, mới sau; chỉ chủ cuộc trò chuyện xem được).
        /// limit (1-100) = lấy các tin gần nhất; before = id tin nhắn cũ nhất đang hiện để tải thêm tin cũ hơn. Bỏ trống cả 2 = trả hết
        /// </summary>
        [HttpGet("sessions/{id:guid}/messages")]
        public async Task<IActionResult> GetMessages(Guid id, [FromQuery] Guid? before, [FromQuery] int? limit)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.GetMessagesAsync(userId, id, before, limit);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Gửi câu hỏi trong một cuộc trò chuyện đã có. Body giống POST /api/v1/ai/chat (bỏ qua sessionId)</summary>
        [HttpPost("sessions/{id:guid}/chat")]
        public async Task<IActionResult> ChatInSession(Guid id, [FromBody] AiChatRequest request)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.ChatAsync(userId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người dùng xác nhận đặt 1 ca trong danh sách trợ lý AI vừa gợi ý (messageId = tin trả lời của AI).
        /// Có thể đặt thêm ca liên tiếp (numberOfSlots), dùng mã giảm giá (voucherId), chia tiền (isSplitPayment, participantIds).
        /// Đi qua luồng đặt sân chuẩn: kiểm tra số dư, giữ tiền, gửi vé QR
        /// </summary>
        [HttpPost("messages/{messageId:guid}/book")]
        public async Task<IActionResult> ConfirmBooking(Guid messageId, [FromBody] AiConfirmBookingRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ConfirmBookingAsync(userId, messageId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người dùng xác nhận mở kèo LFG ở 1 ca trong danh sách trợ lý AI vừa gợi ý (ý định CREATE_LFG).
        /// Đi qua luồng tạo kèo chuẩn: đặt sân, giữ tiền, gửi thông báo cho người chơi phù hợp
        /// </summary>
        [HttpPost("messages/{messageId:guid}/lfg")]
        public async Task<IActionResult> ConfirmLfg(Guid messageId, [FromBody] AiConfirmLfgRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.ConfirmLfgAsync(userId, messageId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lời chào, câu hỏi gợi ý, trạng thái bật / tắt và giới hạn của trợ lý. Gọi khi mở màn chat</summary>
        [HttpGet("config")]
        public async Task<IActionResult> GetConfig()
        {
            var res = await _service.GetConfigAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Chấm câu trả lời của trợ lý: { feedback: "LIKE" | "DISLIKE" | null }. null = bỏ chấm</summary>
        [HttpPut("messages/{messageId:guid}/feedback")]
        public async Task<IActionResult> SetFeedback(Guid messageId, [FromBody] AiFeedbackRequest? request)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.SetFeedbackAsync(userId, messageId, request?.Feedback);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Xóa một cuộc trò chuyện</summary>
        [HttpDelete("sessions/{id:guid}")]
        public async Task<IActionResult> DeleteSession(Guid id)
        {
            if (!TryGetUserId(out var userId)) return Unauthorized();
            var res = await _service.DeleteSessionAsync(userId, id);
            return StatusCode(res.StatusCode, res);
        }
    }
}
