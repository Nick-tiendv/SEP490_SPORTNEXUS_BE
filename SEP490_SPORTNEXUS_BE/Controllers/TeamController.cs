using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using SEP490_SPORTNEXUS_BE.Services.ResponseModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    [Route("api/v1/teams")]
    [ApiController]
    public class TeamController : ControllerBase
    {
        private readonly ITeamService _service;

        public TeamController(ITeamService service)
        {
            _service = service;
        }

        /// <summary>
        /// Tạo Đội / Cặp đôi mới để tham gia các giải đấu đôi hoặc đồng đội (Bóng đá, Bóng rổ, Cầu lông đôi,...).
        /// Người tạo là đội trưởng; những người trong memberAccountIds / memberPhones sẽ nhận lời mời và phải chấp nhận mới vào đội
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateTeam([FromBody] CreateTeamRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.CreateTeamAsync(userId, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách các Đội mà người chơi đang đăng nhập sở hữu hoặc là thành viên
        /// </summary>
        [HttpGet("my-teams")]
        [Authorize]
        public async Task<IActionResult> GetMyTeams()
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid userId))
                return Unauthorized();

            var res = await _service.GetMyTeamsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xem chi tiết thông tin Đội và danh sách các thành viên
        /// </summary>
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetTeamDetail(Guid id)
        {
            Guid? viewerId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var vid) ? vid : null;
            var res = await _service.GetTeamDetailAsync(id, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách thành viên của Đội
        /// </summary>
        [HttpGet("{id:guid}/members")]
        public async Task<IActionResult> GetTeamMembers(Guid id)
        {
            Guid? viewerId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var vid) ? vid : null;
            var res = await _service.GetTeamMembersAsync(id, viewerId, User.IsInRole("Admin"));
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đội trưởng xóa thành viên khỏi đội (bị chặn khi đội đang thi đấu giải chưa kết thúc).
        /// Thành viên tự truyền ID của mình = rời đội (nên dùng POST /teams/{id}/leave)
        /// </summary>
        [HttpDelete("{id:guid}/members/{accountId:guid}")]
        [Authorize]
        public async Task<IActionResult> RemoveMember(Guid id, Guid accountId)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid callerUserId))
                return Unauthorized();

            var res = await _service.RemoveTeamMemberAsync(callerUserId, id, accountId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tìm kiếm đội theo tên đội hoặc tên đội trưởng (có phân trang).
        /// sportCategoryId: chỉ đội của môn này; excludeLocked = true: bỏ đội đang bị khóa (dùng cho màn chọn đội thách đấu / đăng ký giải)
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> SearchTeams([FromQuery] string? keyword, [FromQuery] int page = 1, [FromQuery] int pageSize = 10,
            [FromQuery] Guid? sportCategoryId = null, [FromQuery] bool excludeLocked = false)
        {
            var res = await _service.SearchTeamsAsync(keyword, page, pageSize, sportCategoryId, excludeLocked);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Sửa thông tin đội: tên, mô tả, logo (chỉ đội trưởng; gửi field nào sửa field đó)
        /// </summary>
        [HttpPut("{id:guid}")]
        [Authorize]
        public async Task<IActionResult> UpdateTeam(Guid id, [FromBody] UpdateTeamRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.UpdateTeamAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Giải tán đội (chỉ đội trưởng). Bị chặn nếu đội đang đăng ký giải chưa kết thúc; lịch sử giải vẫn được giữ
        /// </summary>
        [HttpDelete("{id:guid}")]
        [Authorize]
        public async Task<IActionResult> DisbandTeam(Guid id)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DisbandTeamAsync(userId.Value, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chuyển quyền đội trưởng cho một thành viên khác trong đội
        /// </summary>
        [HttpPut("{id:guid}/captain")]
        [Authorize]
        public async Task<IActionResult> TransferCaptain(Guid id, [FromBody] TransferCaptainRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.TransferCaptainAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Rời đội (thành viên). Đội trưởng phải chuyển quyền trước; bị chặn khi đội đang thi đấu giải chưa kết thúc
        /// </summary>
        [HttpPost("{id:guid}/leave")]
        [Authorize]
        public async Task<IActionResult> LeaveTeam(Guid id)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.LeaveTeamAsync(userId.Value, id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Tải logo đội lên (multipart/form-data, field "file"; JPG/PNG/WEBP, tối đa 5MB) - chỉ đội trưởng
        /// </summary>
        [HttpPost("{id:guid}/logo")]
        [Authorize]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadLogo(Guid id, IFormFile file)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();
            if (file == null) return BadRequest(new ApiResponse<object?> { StatusCode = 400, Message = "Vui lòng chọn ảnh để tải lên.", Data = null });

            await using var stream = file.OpenReadStream();
            var res = await _service.UploadLogoAsync(userId.Value, id, stream, file.FileName, UploadFiles.ContentType(file), file.Length);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lịch sử giải đấu của đội (giải đang diễn ra hiển thị trước)
        /// </summary>
        [HttpGet("{id:guid}/tournaments")]
        public async Task<IActionResult> GetTeamTournaments(Guid id)
        {
            var res = await _service.GetTeamTournamentsAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        // ============================== LỜI MỜI ==============================

        /// <summary>
        /// Đội trưởng gửi lời mời tham gia đội (theo accountId hoặc phone). Lời mời hết hạn sau 7 ngày, người được mời nhận thông báo
        /// </summary>
        [HttpPost("{id:guid}/invitations")]
        [Authorize]
        public async Task<IActionResult> InviteMember(Guid id, [FromBody] CreateTeamInvitationRequest request)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.InviteMemberAsync(userId.Value, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đội trưởng xem các lời mời đội đã gửi. status: ALL (mặc định) | PENDING | ACCEPTED | DECLINED | CANCELLED | EXPIRED
        /// </summary>
        [HttpGet("{id:guid}/invitations")]
        [Authorize]
        public async Task<IActionResult> GetTeamInvitations(Guid id, [FromQuery] string? status)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetTeamInvitationsAsync(userId.Value, id, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lời mời tôi nhận được. status: PENDING (mặc định) | ALL | ACCEPTED | DECLINED | CANCELLED | EXPIRED
        /// </summary>
        [HttpGet("invitations/me")]
        [Authorize]
        public async Task<IActionResult> GetMyInvitations([FromQuery] string? status)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.GetMyInvitationsAsync(userId.Value, status);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Chấp nhận lời mời và tham gia đội
        /// </summary>
        [HttpPost("invitations/{invitationId:guid}/accept")]
        [Authorize]
        public async Task<IActionResult> AcceptInvitation(Guid invitationId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.AcceptInvitationAsync(userId.Value, invitationId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Từ chối lời mời
        /// </summary>
        [HttpPost("invitations/{invitationId:guid}/decline")]
        [Authorize]
        public async Task<IActionResult> DeclineInvitation(Guid invitationId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.DeclineInvitationAsync(userId.Value, invitationId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Đội trưởng hủy lời mời đang chờ phản hồi
        /// </summary>
        [HttpDelete("invitations/{invitationId:guid}")]
        [Authorize]
        public async Task<IActionResult> CancelInvitation(Guid invitationId)
        {
            var userId = GetCurrentUserId();
            if (!userId.HasValue) return Unauthorized();

            var res = await _service.CancelInvitationAsync(userId.Value, invitationId);
            return StatusCode(res.StatusCode, res);
        }

        private Guid? GetCurrentUserId()
        {
            var idClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(idClaim, out var id) ? id : null;
        }
    }
}

