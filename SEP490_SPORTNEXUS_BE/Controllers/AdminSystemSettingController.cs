using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SEP490_SPORTNEXUS_BE.Services.IServices;
using SEP490_SPORTNEXUS_BE.Services.RequestModel;
using System;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SEP490_SPORTNEXUS_BE.API.Controllers
{
    /// <summary>Cấu hình toàn bộ quy tắc thời gian và tiền của hệ thống (đặt sân, hủy, LFG, giải đấu, Fair Play, Elo, ví, cộng đồng, mã xác thực)</summary>
    [ApiController]
    [Route("api/v1/admin/system-settings")]
    [Authorize(Roles = "Admin")]
    public class AdminSystemSettingController : ControllerBase
    {
        private readonly ISystemSettingService _service;

        public AdminSystemSettingController(ISystemSettingService service)
        {
            _service = service;
        }

        // GET: api/v1/admin/system-settings
        // data: [{ group, groupLabel, items: [{ key, label, unit, value, defaultValue, min, max, isInteger, isPublic, updatedAt, updatedById }] }]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var result = await _service.GetAllAsync();
            return StatusCode(result.StatusCode, result);
        }

        // GET: api/v1/master-data/rules   (không cần đăng nhập)
        // data: { "LfgLockMinutes": 2880, "BookingMaxSlotsPerOrder": 24, ... }: web / app đọc để hiện chữ và chặn nhập theo đúng giá trị Admin đang đặt
        [HttpGet("/api/v1/master-data/rules")]
        [AllowAnonymous]
        public IActionResult GetPublicRules()
        {
            var result = _service.GetPublicRules();
            return StatusCode(result.StatusCode, result);
        }

        // POST: api/v1/admin/system-settings/elo-preview   body: { "values": { "EloRankSilver": 1050 } }   (chỉ key nhóm ELO, không lưu gì)
        // data: { ranks: [{ rank, from, playersBefore, playersAfter, teamsBefore, teamsAfter }], playersChanged, teamsChanged, samples: [{ gap, favoriteWinPercent, favoriteWinDelta, underdogWinDelta }] }
        [HttpPost("elo-preview")]
        public async Task<IActionResult> PreviewElo([FromBody] UpdateSystemSettingsRequest? request)
        {
            var result = await _service.PreviewEloAsync(request);
            return StatusCode(result.StatusCode, result);
        }

        // PUT: api/v1/admin/system-settings   body: { "values": { "BookingCancelPartialRefundPercent": 70, "LfgLockMinutes": 1440 } }
        // Key không gửi giữ nguyên; áp dụng ngay cho mọi thao tác sau đó
        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateSystemSettingsRequest request)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var adminId)) return Unauthorized();
            var result = await _service.UpdateAsync(adminId, request);
            return StatusCode(result.StatusCode, result);
        }
    }
}
