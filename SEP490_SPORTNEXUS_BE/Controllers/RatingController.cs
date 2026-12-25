using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Elo theo môn (chỉ cộng / trừ qua trận giải đấu, không tính trong LFG)</summary>
    [Route("api/v1/ratings")]
    [ApiController]
    public class RatingController : ControllerBase
    {
        private readonly IRatingService _service;
        public RatingController(IRatingService service) { _service = service; }

        /// <summary>Elo cá nhân của tôi theo môn và Elo các đội tôi tham gia, kèm hạng</summary>
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> GetMine()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyRatingsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Hồ sơ đa môn của 1 người chơi: Elo cá nhân, hạng và thứ hạng ở từng môn</summary>
        [HttpGet("users/{userId:guid}")]
        [Authorize]
        public async Task<IActionResult> GetUserProfile(Guid userId)
        {
            var res = await _service.GetUserProfileAsync(userId);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Bảng xếp hạng Elo của 1 môn. ratingType: PERSONAL (mặc định) | TEAM</summary>
        [HttpGet("leaderboard")]
        public async Task<IActionResult> Leaderboard([FromQuery] Guid sportCategoryId, [FromQuery] string? ratingType, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            var res = await _service.GetLeaderboardAsync(sportCategoryId, ratingType, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }
    }
}
