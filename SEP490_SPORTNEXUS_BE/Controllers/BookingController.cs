using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/bookings")]
    [ApiController]
    public class BookingController : ControllerBase
    {
        private readonly IBookingService _service;
        public BookingController(IBookingService service)
        {
            _service = service;
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateBooking([FromBody] CreateBookingRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.CreateBookingAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Giữ chỗ tạm khi sang trang thanh toán. Body giống POST /api/v1/bookings (courtSlotId, numberOfSlots, courtSlotIds).
        /// Ca chuyển Locking trong 5 phút (heldUntil), người khác thấy xám qua SignalR "courtSlotsChanged"; gọi lại để gia hạn.
        /// Chọn lượt mới thì các ca đang giữ trước đó được nhả. 409 = ca đã bị người khác giữ / đặt
        /// </summary>
        [HttpPost("hold")]
        [Authorize]
        public async Task<IActionResult> HoldSlots([FromBody] CreateBookingRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.HoldSlotsAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Nhả mọi ca đang giữ chỗ tạm (rời trang thanh toán / quay lại chọn ca)</summary>
        [HttpDelete("hold")]
        [Authorize]
        public async Task<IActionResult> ReleaseHolds()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.ReleaseHoldsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Kiểm tra trước khi đặt: người dùng đã có lịch chơi (đơn đặt sân / kèo LFG) trùng giờ với các ca sắp đặt chưa.
        /// Body giống POST /api/v1/bookings (courtSlotId, numberOfSlots, courtSlotIds). Không đặt sân, không giữ ca.
        /// hasConflict = true thì FE hỏi "Bạn đã có suất đặt khung giờ này, bạn có muốn tiếp tục đặt không?" rồi mới gọi đặt sân
        /// </summary>
        [HttpPost("schedule-conflicts")]
        [Authorize]
        public async Task<IActionResult> CheckScheduleConflicts([FromBody] CreateBookingRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out Guid userId)) return Unauthorized();
            var res = await _service.CheckScheduleConflictsAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người tạo đơn chia tiền trả nốt phần của những người chưa góp để xác nhận đơn ngay
        /// (những người chưa góp được bỏ khỏi đơn)
        /// </summary>
        [HttpPost("{bookingId:guid}/pay-remaining")]
        [Authorize]
        public async Task<IActionResult> PayRemaining(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.PayRemainingAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Người được mời trả phần của mình cho đơn chia tiền (tiền tạm giữ trong ví của chính họ tới khi chơi xong).
        /// Đủ người trả thì đơn được xác nhận; quá hạn 30 phút mà chưa đủ thì đơn tự hủy và hoàn tiền
        /// </summary>
        [HttpPost("{bookingId}/join")]
        [Authorize]
        public async Task<IActionResult> JoinBooking(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.JoinBookingAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("{bookingId}/participants")]
        [Authorize]
        public async Task<IActionResult> AddParticipants(Guid bookingId, [FromBody] AddBookingParticipantsRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.AddParticipantsAsync(userId, bookingId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{bookingId}/qr-ticket")]
        [Authorize]
        public async Task<IActionResult> GetQrTicket(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetDynamicQrTicketAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("my-bookings")]
        [Authorize]
        public async Task<IActionResult> GetMyBookings([FromQuery] string? status)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetMyBookingsAsync(userId, status);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("upcoming")]
        [Authorize]
        public async Task<IActionResult> GetUpcomingBookings()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetUpcomingBookingsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("{bookingId:guid}")]
        [Authorize]
        public async Task<IActionResult> GetBookingDetail(Guid bookingId)
        {
            if (User.IsInRole("Admin"))
            {
                var adminRes = await _service.GetAdminBookingDetailAsync(bookingId);
                return StatusCode(adminRes.StatusCode, adminRes);
            }

            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetBookingDetailAsync(userId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("cancellation-reasons")]
        public IActionResult GetCancellationReasons()
        {
            var res = _service.GetCancellationReasons();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem trước mức hoàn tiền khi hủy (bậc thang 7 ngày / 3 ngày / 48h) và số lượt đã hủy trong 30 ngày
        /// </summary>
        [HttpGet("{bookingId:guid}/cancel-preview")]
        [Authorize]
        public async Task<IActionResult> GetCancelPreview(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.GetCancelPreviewAsync(bookingId, userId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("{bookingId}/cancel")]
        [Authorize]
        public async Task<IActionResult> CancelBooking(Guid bookingId, [FromBody] CancelBookingRequest? request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId)) return Unauthorized();

            var res = await _service.CancelBookingAsync(bookingId, userId, request);
            return StatusCode(res.StatusCode, res);
        }

        // =========================================================================
        // PHẦN 2: ROLE COURTOWNER (QUẢN LÝ ĐẶT SÂN, WALK-IN, HỦY SÂN & CHECK-IN)
        // =========================================================================

        [HttpGet("owner")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetOwnerBookings([FromQuery] OwnerBookingFilterRequest filter)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetOwnerBookingsAsync(ownerId, filter);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("owner/{bookingId:guid}")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> GetOwnerBookingDetail(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.GetBookingDetailAsync(ownerId, bookingId, asOwner: true);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("owner/walk-in")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> CreateWalkInBooking([FromBody] CreateWalkInBookingRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.CreateWalkInBookingAsync(ownerId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Danh sách lý do chủ sân hủy đơn (dùng cho CancelReasonId). isJustified = false: lý do không chính đáng, bị trừ Fair Play nặng hơn; isCustom = true: bắt buộc nhập reason</summary>
        [HttpGet("owner/cancellation-reasons")]
        [Authorize(Roles = "Owner")]
        public IActionResult GetOwnerCancellationReasons()
        {
            var res = _service.GetOwnerCancellationReasons();
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("owner/{bookingId:guid}/cancel")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> OwnerCancelBooking(Guid bookingId, [FromBody] OwnerCancelBookingRequest? request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.OwnerCancelBookingAsync(ownerId, bookingId, request);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("owner/{bookingId:guid}/check-in")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> OwnerManualCheckIn(Guid bookingId, [FromBody] OwnerManualCheckInRequest? request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.OwnerManualCheckInAsync(ownerId, bookingId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Kết thúc ca sớm: check-out mọi người chơi đang check-in của đơn (kể cả vé kèo LFG). Không hoàn tiền</summary>
        [HttpPost("owner/{bookingId:guid}/end")]
        [Authorize(Roles = "Owner")]
        public async Task<IActionResult> OwnerEndSession(Guid bookingId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid ownerId)) return Unauthorized();

            var res = await _service.OwnerEndSessionAsync(ownerId, bookingId);
            return StatusCode(res.StatusCode, res);
        }

        // =========================================================================
        // PHẦN 3: ROLE ADMIN (QUẢN LÝ TOÀN SÀN, THỐNG KÊ & XỬ LÝ KHIẾU NẠI)
        // =========================================================================

        [HttpGet("admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminBookings([FromQuery] AdminBookingFilterRequest filter)
        {
            var res = await _service.GetAdminBookingsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("admin/statistics")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminStatistics([FromQuery] AdminBookingStatisticsFilterRequest filter)
        {
            var res = await _service.GetAdminBookingStatisticsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("admin/{bookingId:guid}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAdminBookingDetail(Guid bookingId)
        {
            var res = await _service.GetAdminBookingDetailAsync(bookingId);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPost("admin/{bookingId:guid}/cancel")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AdminCancelBooking(Guid bookingId, [FromBody] AdminCancelBookingRequest? request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid adminId)) return Unauthorized();

            var res = await _service.AdminCancelBookingAsync(adminId, bookingId, request);
            return StatusCode(res.StatusCode, res);
        }
    }
}