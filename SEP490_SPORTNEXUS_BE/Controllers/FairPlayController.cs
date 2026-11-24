using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Fair Play của người chơi: điểm, lịch sử điểm, trận đang chờ đánh giá. Gửi đánh giá: POST /api/v1/reviews/fair-play</summary>
    [Route("api/v1/fair-play")]
    [ApiController]
    [Authorize]
    public class FairPlayController : ControllerBase
    {
        private readonly IFairPlayService _service;
        public FairPlayController(IFairPlayService service) { _service = service; }

        /// <summary>Điểm Fair Play hiện tại, mức tối thiểu để chơi LFG và lịch sử cộng / trừ điểm (mới nhất trước)</summary>
        [HttpGet("me")]
        public async Task<IActionResult> GetMyHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyHistoryAsync(userId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các đánh giá Fair Play tôi đã chấm cho người khác (mới nhất trước), kèm sân / giờ của trận</summary>
        [HttpGet("my-given-ratings")]
        public async Task<IActionResult> GetMyGivenRatings([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetMyGivenRatingsAsync(userId, page, pageSize);
            return StatusCode(res.StatusCode, res);
        }

        /// <summary>Các trận tôi đã check-in, còn trong hạn đánh giá, kèm những người chơi cùng tôi chưa đánh giá</summary>
        [HttpGet("pending-ratings")]
        public async Task<IActionResult> GetPendingRatings()
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Unauthorized();
            var res = await _service.GetPendingRatingsAsync(userId);
            return StatusCode(res.StatusCode, res);
        }
    }
}
