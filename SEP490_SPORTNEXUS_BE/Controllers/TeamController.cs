using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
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
        /// Tạo Đội / Cặp đôi mới để tham gia các giải đấu đôi hoặc đồng đội (Bóng đá, Bóng rổ, Cầu lông đôi,...)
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
            var res = await _service.GetTeamDetailAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Lấy danh sách thành viên của Đội
        /// </summary>
        [HttpGet("{id:guid}/members")]
        public async Task<IActionResult> GetTeamMembers(Guid id)
        {
            var res = await _service.GetTeamMembersAsync(id);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Thêm thành viên vào Đội (qua AccountId hoặc số điện thoại)
        /// </summary>
        [HttpPost("{id:guid}/members")]
        [Authorize]
        public async Task<IActionResult> AddMember(Guid id, [FromBody] AddTeamMemberRequest request)
        {
            var userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!Guid.TryParse(userIdStr, out Guid captainUserId))
                return Unauthorized();

            var res = await _service.AddTeamMemberAsync(captainUserId, id, request);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>
        /// Xóa thành viên khỏi Đội hoặc thành viên tự rời đội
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
    }
}

