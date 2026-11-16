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
    /// LFG - Ghép kèo: chủ kèo đặt sân và tìm thêm người chơi; người chơi trả phần tiền của mình qua ví
    /// </summary>
    [Route("api/v1/lfgs")]
    [ApiController]
    public class LfgController : ControllerBase
    {
        private readonly ILfgService _service;

        public LfgController(ILfgService service)
        {
            _service = service;
        }

        // ============================== XEM KÈO ==============================

        /// <summary>
        /// Danh sách kèo đang mở (còn suất, chưa tới giờ). Lọc: categoryId, keyword (tên sân / khu vực / mô tả),
        /// lat + lng + radiusKm (gần tôi), fromTime / toTime, skillLevelTag, maxPricePerPerson.
        /// sortBy: soonest (mặc định) | nearest | price_asc | newest. Có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Search([FromQuery] LfgSearchRequest request)
        {
            var res = await _service.SearchAsync(request, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kèo tôi tạo. status: OPEN | FILLED | CANCELLED (bỏ trống = tất cả)
        /// </summary>
        /// <summary>Kèo đang mở phù hợp nhất với tôi (theo khảo sát: môn, trình độ, lịch rảnh, khu vực, nội dung hay chơi; và hành vi), kèm lý do</summary>
        [HttpGet("recommended")]
        [Authorize]
        public async Task<IActionResult> Recommended([FromQuery] int limit = 20)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetRecommendedAsync(userId, limit);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-cards")]
        [Authorize]
        public async Task<IActionResult> GetMyCards([FromQuery] string? status)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetMyCardsAsync(userId.Value, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kèo tôi đã tham gia / xin tham gia. status: PENDING | ACCEPTED | REJECTED | LEFT | REMOVED | CANCELLED
        /// </summary>
        [HttpGet("joined")]
        [Authorize]
        public async Task<IActionResult> GetJoined([FromQuery] string? status, [FromQuery] string? sort)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            // sort: play_time (mặc định) | joined | created
            var res = await _service.GetJoinedCardsAsync(userId.Value, status, sort);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết kèo: sân, giờ, chủ kèo, người tham gia, số suất còn lại, giá mỗi người.
        /// Chủ kèo thấy thêm người đang chờ duyệt / đã rời
        /// </summary>
        [HttpGet("{cardId:guid}")]
        public async Task<IActionResult> GetDetail(Guid cardId)
        {
            var res = await _service.GetDetailAsync(cardId, GetCurrentUserId());
            return StatusCode(res.StatusCode, res);
        }

        // ============================== CHỦ KÈO ==============================

        /// <summary>
        /// Tạo kèo: hệ thống đặt ca sân (trừ 100% tiền sân từ ví chủ kèo) rồi mở kèo tìm người.
        /// pricePerPerson bỏ trống = chia đều tiền sân cho (slotsNeeded + chủ kèo)
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create([FromBody] CreateLfgRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CreateAsync(userId.Value, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa kèo: tổng số người cần (không nhỏ hơn số người đã vào), trình độ, mô tả, bật/tắt duyệt
        /// </summary>
        [HttpPut("{cardId:guid}")]
        [Authorize]
        public async Task<IActionResult> Update(Guid cardId, [FromBody] UpdateLfgRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ kèo tự hủy kèo khi kèo chưa chốt (trước 48 giờ so với giờ chơi): hoàn 100% cho người tham gia và 100% tiền sân,
        /// chủ kèo bị trừ 10 điểm Fair Play. Kèo đã chốt thì dùng POST /{cardId}/cancel-requests
        /// </summary>
        [HttpPost("{cardId:guid}/cancel")]
        [Authorize]
        public async Task<IActionResult> Cancel(Guid cardId, [FromBody] CancelLfgRequest? request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CancelAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Duyệt người chơi đang chờ (kèo bật duyệt): trừ tiền người chơi và cấp vé QR
        /// </summary>
        [HttpPost("{cardId:guid}/participants/{userId:guid}/approve")]
        [Authorize]
        public async Task<IActionResult> Approve(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.ApproveAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Từ chối người chơi đang chờ duyệt
        /// </summary>
        [HttpPost("{cardId:guid}/participants/{userId:guid}/reject")]
        [Authorize]
        public async Task<IActionResult> Reject(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.RejectAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ kèo loại người chơi đã vào kèo (hoàn 100% tiền, mở lại 1 suất)
        /// </summary>
        [HttpDelete("{cardId:guid}/participants/{userId:guid}")]
        [Authorize]
        public async Task<IActionResult> RemoveParticipant(Guid cardId, Guid userId)
        {
            var hostId = GetCurrentUserId();
            if (!hostId.HasValue) return Unauthorized();

            var res = await _service.RemoveParticipantAsync(hostId.Value, cardId, userId);
            return StatusCode(res.StatusCode, res);
        }

        // ============================== NGƯỜI CHƠI ==============================

        /// <summary>
        /// Nhận suất trong kèo (body không bắt buộc). Có thể kéo theo bạn bè (friendIds): friendPayMode SELF = mỗi bạn tự xác nhận
        /// và trả trong 24 giờ; PAYER = bạn trả hộ cả nhóm. Kèo đối kháng chọn phe A / B (side).
        /// Kèo không cần duyệt: trừ tiền ngay và có vé QR. Kèo cần duyệt: gửi yêu cầu cho cả nhóm, chỉ trừ tiền khi chủ kèo duyệt
        /// </summary>
        [HttpPost("{cardId:guid}/claim")]
        [Authorize]
        public async Task<IActionResult> ClaimSlot(Guid cardId, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ClaimLfgRequest? request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.ClaimSlotAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Người được mời đi cùng xác nhận vào kèo: tạm giữ phần tiền của mình và nhận vé QR</summary>
        [HttpPost("{cardId:guid}/invitation/accept")]
        [Authorize]
        public async Task<IActionResult> AcceptInvitation(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.AcceptInvitationAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Người được mời đi cùng từ chối: suất giữ chỗ được mở lại cho người khác</summary>
        [HttpPost("{cardId:guid}/invitation/decline")]
        [Authorize]
        public async Task<IActionResult> DeclineInvitation(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.DeclineInvitationAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người đã mời bạn bè (chủ kèo hoặc người nhận nhiều suất) bỏ bớt một người trong nhóm của mình:
        /// đang chờ xác nhận thì hủy lời mời; đã vào thì hoàn tiền (cho người trả hộ hoặc cho chính người đó)
        /// </summary>
        [HttpDelete("{cardId:guid}/group/{friendId:guid}")]
        [Authorize]
        public async Task<IActionResult> RemoveGroupMember(Guid cardId, Guid friendId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.RemoveGroupMemberAsync(userId.Value, cardId, friendId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Hủy suất (bắt buộc lý do: chọn từ GET /cancel-reasons hoặc tự nhập), hoặc rút yêu cầu đang chờ duyệt / từ chối lời mời.
        /// Kèo chưa chốt (trước 48 giờ): hoàn 100%, suất được mở lại. Kèo đã chốt (từ 48 giờ trở xuống): không hoàn tiền,
        /// tiền đang giữ chuyển thẳng vào số dư của chủ kèo để đền bù, bị trừ 10 điểm Fair Play
        /// </summary>
        [HttpPost("{cardId:guid}/leave")]
        [Authorize]
        public async Task<IActionResult> Leave(Guid cardId, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] LeaveLfgRequest? request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.LeaveAsync(userId.Value, cardId, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Lý do hủy có sẵn (hủy suất, xin hủy kèo)</summary>
        [HttpGet("cancel-reasons")]
        public IActionResult GetCancelReasons()
        {
            var res = _service.GetCancelReasons();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chủ kèo xin hủy kèo đã chốt (trong 48 giờ trước giờ chơi) kèm lý do. Mọi người đã vào kèo bỏ phiếu trong tối đa 24 giờ
        /// (chậm nhất 1 giờ trước giờ chơi). Tất cả đồng ý: hủy kèo, không ai được hoàn tiền và chủ kèo bị trừ 10 điểm Fair Play.
        /// Có người không đồng ý / hết hạn: kèo vẫn diễn ra
        /// </summary>
        [HttpPost("{cardId:guid}/cancel-requests")]
        [Authorize]
        public async Task<IActionResult> CreateCancelRequest(Guid cardId, [FromBody] CreateLfgCancelRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.CreateCancelRequestAsync(userId.Value, cardId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Yêu cầu hủy gần nhất của kèo và kết quả bỏ phiếu (chủ kèo / người trong kèo)</summary>
        [HttpGet("{cardId:guid}/cancel-requests/latest")]
        [Authorize]
        public async Task<IActionResult> GetCancelRequest(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.GetCancelRequestAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Người trong kèo bỏ phiếu đồng ý / không đồng ý hủy kèo</summary>
        [HttpPost("{cardId:guid}/cancel-requests/{requestId:guid}/vote")]
        [Authorize]
        public async Task<IActionResult> VoteCancelRequest(Guid cardId, Guid requestId, [FromBody] LfgCancelVoteRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            var res = await _service.VoteCancelRequestAsync(userId.Value, cardId, requestId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Vé QR check-in của người tham gia kèo (chủ kèo dùng vé của đơn đặt sân)
        /// </summary>
        [HttpGet("{cardId:guid}/qr-ticket")]
        [Authorize]
        public async Task<IActionResult> GetQrTicket(Guid cardId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetQrTicketAsync(userId.Value, cardId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}
