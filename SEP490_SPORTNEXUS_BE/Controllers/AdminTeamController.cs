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
    /// Admin quản lý / kiểm duyệt đội thi đấu: xem toàn bộ, thống kê, khóa / mở khóa, giải tán
    /// </summary>
    [Route("api/v1/admin/teams")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminTeamController : ControllerBase
    {
        private readonly IAdminTeamService _service;

        public AdminTeamController(IAdminTeamService service)
        {
            _service = service;
        }

        /// <summary>
        /// Danh sách toàn bộ đội. Lọc: keyword (tên đội, tên / SĐT đội trưởng), captainId,
        /// status (all | active | locked | disbanded); có phân trang
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetTeams([FromQuery] AdminTeamFilterRequest filter)
        {
            var res = await _service.GetTeamsAsync(filter);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thống kê đội: tổng số, đang hoạt động, bị khóa, đã giải tán, đội mới trong tháng, số đội đang thi đấu
        /// </summary>
        [HttpGet("statistics")]
        public async Task<IActionResult> GetStatistics()
        {
            var res = await _service.GetStatisticsAsync();
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chi tiết đội (kể cả đã giải tán): đội trưởng, thành viên, các giải đã tham gia, thông tin khóa
        /// </summary>
        [HttpGet("{teamId:guid}")]
        public async Task<IActionResult> GetTeamDetail(Guid teamId)
        {
            var res = await _service.GetTeamDetailAsync(teamId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Khóa đội vi phạm (bắt buộc lý do). Đội bị khóa không đăng ký giải, không mời / nhận thành viên,
        /// không sửa thông tin; lời mời đang chờ bị hủy và đội trưởng nhận thông báo
        /// </summary>
        [HttpPatch("{teamId:guid}/lock")]
        public async Task<IActionResult> LockTeam(Guid teamId, [FromBody] LockTeamRequest request)
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(idClaim, out var adminId)) return Unauthorized();

            var res = await _service.LockTeamAsync(adminId, teamId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Mở khóa đội
        /// </summary>
        [HttpPatch("{teamId:guid}/unlock")]
        public async Task<IActionResult> UnlockTeam(Guid teamId)
        {
            Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var adminId);
            var res = await _service.UnlockTeamAsync(teamId, adminId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Giải tán đội (xóa mềm, giữ lịch sử giải). Bị chặn nếu đội đang tham gia giải chưa kết thúc,
        /// có kèo đội đang chờ đội nhận hoặc kèo đội sắp đá; toàn bộ thành viên nhận thông báo
        /// </summary>
        [HttpDelete("{teamId:guid}")]
        public async Task<IActionResult> DisbandTeam(Guid teamId, [FromBody] AdminDisbandTeamRequest? request)
        {
            Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var adminId);
            var res = await _service.DisbandTeamAsync(teamId, request, adminId);
            return StatusCode(res.StatusCode, res);
        }
    }
}
