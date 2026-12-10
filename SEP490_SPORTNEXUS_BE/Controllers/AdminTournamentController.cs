using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Admin quản lý giải đấu toàn hệ thống (xem chi tiết / bracket dùng API công khai /tournaments/{id})</summary>
    [Route("api/v1/admin/tournaments")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminTournamentController : ControllerBase
    {
        private readonly IAdminTournamentService _service;
        private readonly ITournamentService _tournamentService;

        public AdminTournamentController(IAdminTournamentService service, ITournamentService tournamentService)
        {
            _service = service;
            _tournamentService = tournamentService;
        }

        private bool TryGetAdminId(out Guid adminId) => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out adminId);

        /// <summary>
        /// Danh sách giải (kể cả giải bị khóa / đã hủy). Lọc: keyword, status, facilityId, ownerId, isLocked,
        /// approvalStatus (PENDING = yêu cầu tổ chức của người chơi đang chờ duyệt),
        /// awaitingSettlement (true = giải quá hạn chờ Admin chốt). keyword tìm tên giải, cơ sở, Ban tổ chức.
        /// Sắp xếp: giải bị khóa trước, rồi mới tạo trước
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? keyword, [FromQuery] string? status, [FromQuery] Guid? facilityId,
            [FromQuery] Guid? ownerId, [FromQuery] bool? isLocked, [FromQuery] string? approvalStatus, [FromQuery] bool? awaitingSettlement,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetTournamentsAsync(keyword, status, facilityId, ownerId, isLocked, page, pageSize, approvalStatus, awaitingSettlement);
            return StatusCode(res.StatusCode, res);
        }

        [HttpGet("statistics")]
        public async Task<IActionResult> Statistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Khóa giải vi phạm: ẩn khỏi danh sách công khai, ngừng nhận đăng ký, chủ sân không thao tác được</summary>
        [HttpPatch("{id:guid}/lock")]
        public async Task<IActionResult> Lock(Guid id, [FromBody] ReasonRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetLockAsync(adminId, id, true, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        [HttpPatch("{id:guid}/unlock")]
        public async Task<IActionResult> Unlock(Guid id)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.SetLockAsync(adminId, id, false, null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Duyệt công khai yêu cầu tổ chức giải của người chơi: chỉ khi chủ sân đã đồng ý (PENDING_ADMIN)</summary>
        [HttpPatch("{id:guid}/approve")]
        public async Task<IActionResult> Approve(Guid id)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.ReviewRequestAsync(adminId, id, true, null);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Từ chối yêu cầu tổ chức giải (bắt buộc lý do)</summary>
        [HttpPatch("{id:guid}/reject")]
        public async Task<IActionResult> Reject(Guid id, [FromBody] ReasonRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _service.ReviewRequestAsync(adminId, id, false, request?.Reason);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chốt giải quá ngày kết thúc 48h mà chưa có kết quả (awaitingAdminSettlementAt != null).
        /// action: PAY_ORGANIZER (chuyển lệ phí cho Ban tổ chức, giải FINISHED) | REFUND_PLAYERS (hoàn 100% lệ phí người chơi, giải CANCELLED)
        /// </summary>
        [HttpPost("{id:guid}/settle-overdue")]
        public async Task<IActionResult> SettleOverdue(Guid id, [FromBody] SettleOverdueTournamentRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _tournamentService.SettleOverdueAsync(adminId, id, request?.Action, request?.Note);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Admin hủy giải: hoàn lệ phí, trả quỹ thưởng chưa dùng cho chủ sân, thông báo mọi người.
        /// rentRefundPercent: % hoàn tiền thuê các ca chưa đá cho Ban tổ chức (bỏ trống = 100%)
        /// </summary>
        [HttpPatch("{id:guid}/cancel")]
        public async Task<IActionResult> Cancel(Guid id, [FromBody] AdminCancelTournamentRequest request)
        {
            if (!TryGetAdminId(out var adminId)) return Unauthorized();
            var res = await _tournamentService.CancelTournamentAsync(adminId, id, request?.Reason, true, request?.RentRefundPercent);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Demo: lấp suất còn trống của giải bằng người chơi / đội đăng ký qua luồng thật (trừ lệ phí vào ví).
        /// count bỏ trống = lấp đủ. createTeams = true: thiếu thì tự tạo tài khoản người chơi (ví nạp sẵn 2.000.000đ, mật khẩu Demo@123) và lập đội mới
        /// </summary>
        [HttpPost("{id:guid}/demo-fill")]
        public async Task<IActionResult> DemoFill(Guid id, [FromQuery] int? count, [FromQuery] bool createTeams,
            [FromServices] IDemoTournamentFillService filler)
        {
            var res = await filler.FillAsync(id, count, createTeams);
            return StatusCode(res.StatusCode, res);
        }
    }
}
